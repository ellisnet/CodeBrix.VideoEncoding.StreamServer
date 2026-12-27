using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using CodeBrix.VideoEncoding.StreamServer.Access;
using CodeBrix.VideoEncoding.StreamServer.Paths;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>
/// Makes links with which somebody can watch one stream for a limited time, without a user name and password. The server only
/// needs the public key, in <see cref="StreamServerOptions.ViewingLinkPublicKeys" />; whoever has the private key makes the
/// links, for example a web shop on another computer.
/// </summary>
/// <remarks>
/// Everybody who has a link can use it until it runs out, so keep the time short, and use encrypted addresses. Links that are
/// out cannot be called back one by one; with a new key pair all of them stop working. This class can be used from any thread.
/// </remarks>
public sealed class ViewingLinkSigner : IDisposable
{
    private readonly ECDsa key;
    private readonly SigningCredentials credentials;

    private ViewingLinkSigner(ECDsa key)
    {
        this.key = key;
        credentials = new SigningCredentials(new ECDsaSecurityKey(key), SecurityAlgorithms.EcdsaSha256)
        {
            CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false }
        };
        PublicKey = key.ExportSubjectPublicKeyInfoPem();
    }

    /// <summary>The public key as PEM text, for <see cref="StreamServerOptions.ViewingLinkPublicKeys" />.</summary>
    public string PublicKey { get; }

    /// <summary>Creates a new key pair. Keep the result of <see cref="ExportPrivateKey" /> to go on with it later.</summary>
    /// <returns>A signer with the new key.</returns>
    public static ViewingLinkSigner Create() => new ViewingLinkSigner(ECDsa.Create(ECCurve.NamedCurves.nistP256));

    /// <summary>Uses a private key from before.</summary>
    /// <param name="privateKey">The key as PEM text, an EC key on the curve P-256.</param>
    /// <returns>The signer.</returns>
    /// <exception cref="ArgumentException">It is not such a key.</exception>
    public static ViewingLinkSigner FromPrivateKey(string privateKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(privateKey);
        ECDsa key = ECDsa.Create();
        try
        {
            key.ImportFromPem(privateKey);
            if (key.KeySize != 256 || !privateKey.Contains("PRIVATE KEY-----", StringComparison.Ordinal))
                throw new ArgumentException("A private EC key on the curve P-256 is expected.", nameof(privateKey));
            return new ViewingLinkSigner(key);
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException)
        {
            key.Dispose();
            throw new ArgumentException("A private EC key on the curve P-256 is expected, as PEM text.", nameof(privateKey), e);
        }
    }

    /// <summary>Uses a private key from a PEM file.</summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The signer.</returns>
    /// <exception cref="ArgumentException">There is no private EC key on the curve P-256 in it.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static ViewingLinkSigner FromPrivateKeyFile(string path) => FromPrivateKey(File.ReadAllText(path));

    /// <summary>The private key as PEM text. Whoever has it can make links, so store it like a password.</summary>
    /// <returns>The key, not encrypted.</returns>
    public string ExportPrivateKey() => key.ExportPkcs8PrivateKeyPem();

    /// <summary>Makes the token that is the secret part of a link.</summary>
    /// <param name="path">The one path that may be watched, for example <c>cam</c>.</param>
    /// <param name="validFor">
    /// For how long watching can be started. Whoever watches then may go on, unless
    /// <see cref="StreamServerOptions.AuthDisconnectOnExpiry" /> is set.
    /// </param>
    /// <param name="viewer">A name to recognize the viewer by, for example in <see cref="StreamServerViewer.UserName" />; or null.</param>
    /// <returns>The token.</returns>
    /// <exception cref="ArgumentException">The path is not usable, or the time is not more than nothing.</exception>
    public string CreateToken(string path, TimeSpan validFor, string viewer = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        string name = path.TrimStart('/');
        if (PathName.FindProblem(name) is string problem) throw new ArgumentException(problem, nameof(path));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(validFor, TimeSpan.Zero);
        Dictionary<string, object> claims = new Dictionary<string, object> { [AccessControl.ViewingLinkPathClaim] = name };
        if (!string.IsNullOrEmpty(viewer)) claims["sub"] = viewer;
        DateTime now = DateTime.UtcNow;
        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
        {
            Audience = AccessControl.ViewingLinkAudience,
            IssuedAt = now,
            Expires = now + validFor,
            Claims = claims,
            SigningCredentials = credentials
        });
    }

    /// <summary>Makes a complete link.</summary>
    /// <param name="address">
    /// The address of the stream, for example <c>rtsps://video.example.com:8322/{path}</c> or
    /// <c>https://video.example.com/live/{path}</c>. The path replaces <c>{path}</c>.
    /// </param>
    /// <param name="path">The one path that may be watched, for example <c>cam</c>.</param>
    /// <param name="validFor">For how long watching can be started.</param>
    /// <param name="viewer">A name to recognize the viewer by, or null.</param>
    /// <returns>The address with the token, ready for a player.</returns>
    /// <exception cref="ArgumentException">The path is not usable, or the time is not more than nothing.</exception>
    public string CreateLink(string address, string path, TimeSpan validFor, string viewer = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(address);
        string token = CreateToken(path, validFor, viewer);
        string link = address.Replace("{path}", path.TrimStart('/'), StringComparison.Ordinal);
        return link + (link.Contains('?') ? "&token=" : "?token=") + token;
    }

    /// <summary>Releases the key.</summary>
    public void Dispose() => key.Dispose();
}
