using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace CodeBrix.VideoEncoding.StreamServer.Access;

/// <summary>
/// The public keys for checking tokens: fixed ones, and those of a key server. The latter are fetched when they are needed,
/// again after an hour, and also when a token names a key that is not among them.
/// </summary>
internal sealed class KeySource : IDisposable
{
    private const string DiscoveryPath = "/.well-known/openid-configuration";

    private static readonly TimeSpan RefreshPeriod = TimeSpan.FromHours(1);

    private readonly IReadOnlyList<SecurityKey> fixedKeys;
    private readonly string keyAddress;
    private readonly string discoveryAddress;
    private readonly ServiceClient client;
    private readonly Action<string> report;
    private readonly SemaphoreSlim fetching = new SemaphoreSlim(1, 1);

    private volatile KeySnapshot current;
    private long lastAttempt;

    public KeySource(IReadOnlyList<SecurityKey> fixedKeys, string keyAddress, string discoveryAddress, string fingerprint, TimeSpan timeout, Action<string> report)
    {
        this.fixedKeys = fixedKeys;
        this.keyAddress = keyAddress;
        if (discoveryAddress != null)
        {
            this.discoveryAddress = discoveryAddress.Contains("/.well-known/", StringComparison.Ordinal)
                ? discoveryAddress
                : discoveryAddress.TrimEnd('/') + DiscoveryPath;
        }

        this.report = report;
        client = new ServiceClient(fingerprint, timeout);
        if (keyAddress == null && discoveryAddress == null) current = new KeySnapshot(fixedKeys, null, long.MaxValue);
    }

    /// <summary>Tokens with made-up keys must not make this server flood the key server.</summary>
    public TimeSpan MinFetchInterval { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>The keys that are known now; null when they could not be fetched.</summary>
    public async Task<KeySnapshot> GetAsync(CancellationToken cancellationToken)
    {
        KeySnapshot known = current;
        return known != null && known.IsFresh(RefreshPeriod) ? known : await FetchAsync(known, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Newer keys than the given ones, or the same when it is too early to ask again.</summary>
    public Task<KeySnapshot> GetNewerAsync(KeySnapshot than, CancellationToken cancellationToken) => FetchAsync(than, cancellationToken);

    /// <summary>Lets the next token fetch the keys again.</summary>
    public void Refresh()
    {
        if (keyAddress == null && discoveryAddress == null) return;
        Interlocked.Exchange(ref lastAttempt, 0);
        KeySnapshot known = current;
        if (known != null) current = new KeySnapshot(known.Keys, known.Issuer, 0);
    }

    public void Dispose() => client.Dispose();

    private async Task<KeySnapshot> FetchAsync(KeySnapshot known, CancellationToken cancellationToken)
    {
        if (keyAddress == null && discoveryAddress == null) return known;
        await fetching.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Somebody else may have fetched them while this call waited.
            if (!ReferenceEquals(current, known)) return current;
            long now = Environment.TickCount64;
            long last = Interlocked.Read(ref lastAttempt);
            double pause = known == null ? Math.Min(2000, MinFetchInterval.TotalMilliseconds) : MinFetchInterval.TotalMilliseconds;
            if (last != 0 && now - last < pause) return known;
            Interlocked.Exchange(ref lastAttempt, Math.Max(1, now));
            current = await FetchAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or FormatException or UriFormatException or InvalidOperationException)
        {
            // The keys from before are still right in nearly every case.
            report(known == null ? $"The keys for checking tokens could not be fetched: {e.Message}" : $"The keys for checking tokens could not be renewed: {e.Message}");
        }
        finally
        {
            fetching.Release();
        }

        return current;
    }

    private async Task<KeySnapshot> FetchAsync(CancellationToken cancellationToken)
    {
        string address = keyAddress;
        string issuer = null;
        if (discoveryAddress != null)
        {
            OpenIdConnectConfiguration description = Parse(
                await DownloadAsync(discoveryAddress, cancellationToken).ConfigureAwait(false), OpenIdConnectConfiguration.Create, "The provider's description");
            issuer = string.IsNullOrEmpty(description.Issuer) ? throw new FormatException("The provider's description names no issuer.") : description.Issuer;
            address ??= description.JwksUri;
            if (string.IsNullOrEmpty(address)) throw new FormatException("The provider's description names no address for keys.");
            if (discoveryAddress.StartsWith("https:", StringComparison.OrdinalIgnoreCase) && !address.StartsWith("https:", StringComparison.OrdinalIgnoreCase))
                throw new FormatException("The provider's keys are not at an https address.");
        }

        JsonWebKeySet set = Parse(await DownloadAsync(address, cancellationToken).ConfigureAwait(false), JsonWebKeySet.Create, "The key set");
        List<SecurityKey> keys = new List<SecurityKey>(fixedKeys);
        foreach (JsonWebKey key in set.Keys)
        {
            // Keys for encryption are not keys for signatures, and shared secrets are never used.
            bool isForSigning = string.IsNullOrEmpty(key.Use) || key.Use == JsonWebKeyUseNames.Sig;
            bool canVerify = key.KeyOps.Count == 0 || key.KeyOps.Contains("verify");
            if (isForSigning && canVerify && (key.Kty is JsonWebAlgorithmsKeyTypes.RSA or JsonWebAlgorithmsKeyTypes.EllipticCurve)) keys.Add(key);
        }

        if (keys.Count == 0) throw new FormatException("The key set has no usable key.");
        return new KeySnapshot(keys, issuer, Math.Max(1, Environment.TickCount64));
    }

    private static T Parse<T>(string json, Func<string, T> parse, string what)
    {
        try
        {
            return parse(json);
        }
        catch (Exception e)
        {
            throw new FormatException(what + " cannot be read.", e);
        }
    }

    private async Task<string> DownloadAsync(string address, CancellationToken cancellationToken)
    {
        (int status, string body) = await client.GetAsync(address, cancellationToken).ConfigureAwait(false);
        return status == 200 ? body : throw new IOException($"{address} answered with status {status}.");
    }
}
