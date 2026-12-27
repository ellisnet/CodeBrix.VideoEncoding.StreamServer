using System;
using System.Collections.Generic;
using System.Text.Json;

namespace CodeBrix.VideoEncoding.StreamServer.Access;

/// <summary>What <see cref="TokenChecker" /> found out about a token.</summary>
internal sealed class TokenResult
{
    public bool IsValid { get; init; }

    /// <summary>Whether newer keys could change the answer.</summary>
    public bool IsUnknownKey { get; init; }

    public string Problem { get; init; }

    public JsonElement Claims { get; init; }

    public string Subject { get; init; }

    public DateTimeOffset? ExpiresAt { get; init; }

    public IReadOnlyList<string> Audiences { get; init; } = [];
}
