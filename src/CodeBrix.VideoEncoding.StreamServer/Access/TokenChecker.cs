using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CodeBrix.VideoEncoding.StreamServer.Access;

/// <summary>Checks the signature and the times of JSON web tokens.</summary>
internal static class TokenChecker
{
    // Only signatures that need a private key. With a shared secret, everybody who can check tokens could make them, and a
    // public key could be abused as one.
    private static readonly string[] Algorithms =
    [
        SecurityAlgorithms.RsaSha256, SecurityAlgorithms.RsaSha384, SecurityAlgorithms.RsaSha512,
        SecurityAlgorithms.RsaSsaPssSha256, SecurityAlgorithms.RsaSsaPssSha384, SecurityAlgorithms.RsaSsaPssSha512,
        SecurityAlgorithms.EcdsaSha256, SecurityAlgorithms.EcdsaSha384, SecurityAlgorithms.EcdsaSha512
    ];

    private static readonly TimeSpan ClockDifference = TimeSpan.FromSeconds(30);

    // Keys can be replaced at any time; a cache in the library would keep old ones alive.
    private static readonly CryptoProviderFactory Crypto = new CryptoProviderFactory { CacheSignatureProviders = false };

    public static async Task<TokenResult> CheckAsync(string token, IEnumerable<SecurityKey> keys, string issuer, string audience, bool needsExpiry)
    {
        TokenValidationParameters parameters = new TokenValidationParameters
        {
            IssuerSigningKeys = keys,
            ValidAlgorithms = Algorithms,
            ValidateIssuer = issuer != null,
            ValidIssuer = issuer,
            ValidateAudience = audience != null,
            ValidAudience = audience,
            RequireExpirationTime = needsExpiry,
            ClockSkew = ClockDifference,
            CryptoProviderFactory = Crypto
        };
        JsonWebTokenHandler handler = new JsonWebTokenHandler { MapInboundClaims = false };
        TokenValidationResult result = await handler.ValidateTokenAsync(token, parameters).ConfigureAwait(false);
        if (!result.IsValid)
        {
            return new TokenResult
            {
                IsUnknownKey = result.Exception is SecurityTokenSignatureKeyNotFoundException or SecurityTokenInvalidSignatureException,
                Problem = Describe(result.Exception)
            };
        }

        JsonWebToken parsed = (JsonWebToken)result.SecurityToken;
        using JsonDocument payload = JsonDocument.Parse(Base64UrlEncoder.DecodeBytes(parsed.EncodedPayload));
        return new TokenResult
        {
            IsValid = true,
            Claims = payload.RootElement.Clone(),
            Subject = parsed.Subject,
            ExpiresAt = parsed.ValidTo == DateTime.MinValue ? null : new DateTimeOffset(parsed.ValidTo, TimeSpan.Zero),
            Audiences = new List<string>(parsed.Audiences)
        };
    }

    // The library's own texts can contain parts of the token.
    private static string Describe(Exception e) => e switch
    {
        SecurityTokenExpiredException => "it has expired",
        SecurityTokenNotYetValidException => "it is not valid yet",
        SecurityTokenNoExpirationException => "it never expires",
        SecurityTokenInvalidIssuerException => "it has another issuer",
        SecurityTokenInvalidAudienceException => "it is meant for another audience",
        SecurityTokenSignatureKeyNotFoundException => "its key is unknown",
        SecurityTokenInvalidAlgorithmException => "it is signed in a way that is not accepted",
        SecurityTokenInvalidSignatureException => "its signature is wrong",
        _ => "it is not a usable token"
    };
}
