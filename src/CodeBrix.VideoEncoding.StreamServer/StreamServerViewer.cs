using System;
using System.Net;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>Somebody who watches, as it was at one moment.</summary>
public sealed class StreamServerViewer
{
    internal StreamServerViewer()
    {
    }

    /// <summary>Identifies the viewer, for <see cref="VideoStreamServer.DisconnectViewer" />.</summary>
    public Guid Id { get; internal init; }

    /// <summary>The path that is watched.</summary>
    public string Path { get; internal init; }

    /// <summary><c>rtsp</c>, <c>rtsps</c>, <c>http</c> or <c>https</c>.</summary>
    public string Protocol { get; internal init; }

    /// <summary>The user name, or the subject of the token or link. Empty for somebody without a login.</summary>
    public string UserName { get; internal init; }

    /// <summary>Where the viewer is.</summary>
    public IPEndPoint RemoteEndPoint { get; internal init; }

    /// <summary>The name of the player program, as it says itself; can be empty.</summary>
    public string UserAgent { get; internal init; }

    /// <summary>Since when.</summary>
    public DateTimeOffset ConnectedAt { get; internal init; }

    /// <summary>When the login or link runs out, or null.</summary>
    public DateTimeOffset? ExpiresAt { get; internal init; }

    /// <summary>How much was sent.</summary>
    public long BytesSent { get; internal init; }

    /// <summary>How often pictures were left out because the connection was too slow.</summary>
    public int SkipCount { get; internal init; }

    internal string Query { get; init; }
}
