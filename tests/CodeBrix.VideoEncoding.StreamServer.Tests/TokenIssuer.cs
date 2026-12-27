using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CodeBrix.VideoEncoding.StreamServer.Tests;

/// <summary>Makes tokens as a login provider does, and publishes its keys.</summary>
internal sealed class TokenIssuer
{
    private RSA key = RSA.Create(2048);
    private string keyId = "key-1";

    public string Issuer { get; set; } = "https://login.example";

    public string PublicKeyPem => key.ExportSubjectPublicKeyInfoPem();

    public void ChangeKey()
    {
        key = RSA.Create(2048);
        keyId = "key-2";
    }

    public string KeySet()
    {
        RSAParameters parameters = key.ExportParameters(false);
        return JsonSerializer.Serialize(new
        {
            keys = new[] { new { kty = "RSA", use = "sig", kid = keyId, alg = "RS256", n = Base64UrlEncoder.Encode(parameters.Modulus), e = Base64UrlEncoder.Encode(parameters.Exponent) } }
        });
    }

    public string Description(string keyAddress) => JsonSerializer.Serialize(new { issuer = Issuer, jwks_uri = keyAddress });

    public string Token(Dictionary<string, object> claims, TimeSpan? validFor = null, string audience = "video")
    {
        DateTime now = DateTime.UtcNow;
        return Sign(claims, now + (validFor ?? TimeSpan.FromHours(1)), audience, new SigningCredentials(new RsaSecurityKey(key) { KeyId = keyId }, SecurityAlgorithms.RsaSha256));
    }

    /// <summary>Uses the public key as if it were a shared secret, an old trick against careless servers.</summary>
    public string TokenSignedWithPublicKey(Dictionary<string, object> claims) => Sign(
        claims, DateTime.UtcNow.AddHours(1), "video", new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(PublicKeyPem)), SecurityAlgorithms.HmacSha256));

    /// <summary>A token that says it needs no signature.</summary>
    public string UnsignedToken(Dictionary<string, object> claims) => Sign(claims, DateTime.UtcNow.AddHours(1), "video", null);

    public static Dictionary<string, object> Allow(string action, string path = null) => new Dictionary<string, object>
    {
        ["sub"] = "me",
        ["mediamtx_permissions"] = new[] { new Dictionary<string, object> { ["action"] = action, ["path"] = path ?? string.Empty } }
    };

    private string Sign(Dictionary<string, object> claims, DateTime expires, string audience, SigningCredentials credentials) =>
        new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer, Audience = audience, Expires = expires, Claims = claims, SigningCredentials = credentials
        });
}
