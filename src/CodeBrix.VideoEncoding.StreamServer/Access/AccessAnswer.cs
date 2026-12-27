using System;
using System.Text.Json;

namespace CodeBrix.VideoEncoding.StreamServer.Access;

/// <summary>Whether somebody may do what was asked.</summary>
internal sealed class AccessAnswer
{
    public static readonly AccessAnswer No = new AccessAnswer();

    private AccessAnswer()
    {
    }

    public bool IsAllowed { get; private init; }

    /// <summary>The user name or the token's subject; empty for somebody without a login.</summary>
    public string UserName { get; private init; }

    /// <summary>When the login ends, if it does.</summary>
    public DateTimeOffset? ExpiresAt { get; private init; }

    /// <summary>What a token says, or an undefined element.</summary>
    public JsonElement Claims { get; private init; }

    /// <summary>Whether a viewing link was used.</summary>
    public bool IsLink { get; private init; }

    public static AccessAnswer Yes(string userName, DateTimeOffset? expiresAt = null, JsonElement claims = default) =>
        new AccessAnswer { IsAllowed = true, UserName = userName ?? string.Empty, ExpiresAt = expiresAt, Claims = claims };

    public AccessAnswer AsLink() => new AccessAnswer { IsAllowed = IsAllowed, UserName = UserName, ExpiresAt = ExpiresAt, Claims = Claims, IsLink = true };
}
