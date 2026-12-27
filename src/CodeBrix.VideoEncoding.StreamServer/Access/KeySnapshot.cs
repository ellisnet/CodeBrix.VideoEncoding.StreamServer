using System;
using System.Collections.Generic;
using Microsoft.IdentityModel.Tokens;

namespace CodeBrix.VideoEncoding.StreamServer.Access;

/// <summary>The keys as they were at one time.</summary>
internal sealed class KeySnapshot
{
    private readonly long fetchedAt;

    /// <param name="keys">The keys.</param>
    /// <param name="issuer">The issuer that the provider named, or null.</param>
    /// <param name="fetchedAt">The tick count; 0 for keys that are due, <see cref="long.MaxValue" /> for ones that never are.</param>
    public KeySnapshot(IReadOnlyList<SecurityKey> keys, string issuer, long fetchedAt)
    {
        Keys = keys;
        Issuer = issuer;
        this.fetchedAt = fetchedAt;
    }

    public IReadOnlyList<SecurityKey> Keys { get; }

    public string Issuer { get; }

    public bool IsFresh(TimeSpan period) => fetchedAt == long.MaxValue || (fetchedAt != 0 && Environment.TickCount64 - fetchedAt < period.TotalMilliseconds);
}
