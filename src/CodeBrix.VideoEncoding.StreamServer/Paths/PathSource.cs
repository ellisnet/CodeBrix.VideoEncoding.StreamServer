using System;
using System.Net;
using CodeBrix.VideoEncoding.Streaming.Core;
using CodeBrix.VideoEncoding.StreamServer.Access;

namespace CodeBrix.VideoEncoding.StreamServer.Paths;

/// <summary>What a path gets its pictures from at the moment: a connection, or a stream of the application.</summary>
internal sealed class PathSource
{
    public Guid Id { get; } = Guid.NewGuid();

    public DateTimeOffset Since { get; } = DateTimeOffset.UtcNow;

    public StreamSourceKind Kind { get; init; }

    /// <summary>Null for a stream of the application.</summary>
    public LiveStreamRelay Relay { get; init; }

    /// <summary>The application's own stream, or null.</summary>
    public LiveStream Own { get; init; }

    /// <summary>What fetches the stream, or null.</summary>
    public RtspReceiver Receiver { get; init; }

    public long PacketsLost => Receiver?.PacketsLost ?? Relay?.PacketsLost ?? 0;

    /// <summary>What the publisher asked, or null.</summary>
    public AccessQuestion Question { get; init; }

    public string UserName { get; init; } = string.Empty;

    public DateTimeOffset? ExpiresAt { get; init; }

    public IPEndPoint RemoteEndPoint { get; init; }

    public LiveStream Stream => Own ?? Relay.Stream;

    /// <summary>Whether pictures have come and more are expected.</summary>
    public bool IsReady { get; set; }

    public DateTimeOffset ReadySince { get; set; }

    public bool IsEnded => Own == null ? Relay.IsCompleted : Own.IsCompleted;

    /// <summary>
    /// Whether two publishers are the same. Without a login there is only the address to tell.
    /// </summary>
    public bool IsSamePublisher(AccessQuestion question, string userName)
    {
        if (Question == null || UserName != userName) return false;
        return userName.Length > 0 || Question.Address.Equals(question.Address);
    }
}
