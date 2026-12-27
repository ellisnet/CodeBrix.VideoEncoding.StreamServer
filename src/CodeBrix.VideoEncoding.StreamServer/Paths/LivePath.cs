using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.Streaming.Core;
using CodeBrix.VideoEncoding.StreamServer.Access;

namespace CodeBrix.VideoEncoding.StreamServer.Paths;

/// <summary>
/// A path that is in use. Everything that can change here belongs to the lock of <see cref="PathManager" />, which also makes
/// all decisions.
/// </summary>
internal sealed class LivePath
{
    public LivePath(string name, PathMatch match)
    {
        Name = name;
        Match = match;
    }

    public string Name { get; }

    public PathMatch Match { get; set; }

    public PathSettings Settings => Match.Settings;

    /// <summary>The source of the moment. After a breakdown it stays until its viewers have waited long enough.</summary>
    public PathSource Source { get; set; }

    /// <summary>When the wait after a breakdown ends, as a tick count, or 0.</summary>
    public long HoldUntil { get; set; }

    /// <summary>What the publisher wished about its viewers, or null.</summary>
    public AccessGrant Grant { get; set; }

    public HashSet<ViewerEntry> Viewers { get; } = new HashSet<ViewerEntry>();

    /// <summary>How many ask for the stream right now and have no place yet.</summary>
    public int WaitingCount { get; set; }

    /// <summary>Completed when there is a stream to watch; replaced when it is gone.</summary>
    public TaskCompletionSource<LiveStream> Ready { get; set; } = NewReady();

    /// <summary>Fetches the stream, or null.</summary>
    public SourceFetcher Fetcher { get; set; }

    /// <summary>Since when nobody has been watching a stream that is there on demand, as a tick count, or 0.</summary>
    public long UnusedSince { get; set; }

    /// <summary>Whether the application started the stream because a viewer asked.</summary>
    public bool WasRequested { get; set; }

    public string LastError { get; set; }

    /// <summary>What viewers who have left already were sent.</summary>
    public long PastBytesSent { get; set; }

    /// <summary>The streams whose viewers are being watched here.</summary>
    public LiveStream Observed { get; set; }

    public bool IsAvailable => Source is { IsReady: true, IsEnded: false };

    /// <summary>Whether nothing would be lost by forgetting this path.</summary>
    public bool IsIdle => Source == null && Fetcher == null && Viewers.Count == 0 && WaitingCount == 0;

    public static TaskCompletionSource<LiveStream> NewReady() => new TaskCompletionSource<LiveStream>(TaskCreationOptions.RunContinuationsAsynchronously);

    public StreamServerPath ToSnapshot()
    {
        LiveStream stream = Source?.Stream;
        long sent = PastBytesSent;
        foreach (ViewerEntry viewer in Viewers) sent += viewer.BytesSent;
        return new StreamServerPath
        {
            Name = Name,
            SettingsName = Settings.Name,
            IsAvailable = IsAvailable,
            AvailableSince = IsAvailable ? Source.ReadySince : null,
            SourceKind = Source?.Kind,
            SourceId = Source?.Id ?? Guid.Empty,
            SourceSince = Source?.Since ?? default,
            PublisherName = Source?.UserName ?? string.Empty,
            PublisherAgent = Source?.Question?.Request.UserAgent ?? string.Empty,
            PublisherQuery = Source?.Question?.Request.Query ?? string.Empty,
            SourceEndPoint = Source?.RemoteEndPoint,
            IsSourceUdp = Source?.Relay?.IsUdp ?? Settings.SourceOverUdp,
            IsSourceExpected = Fetcher != null,
            LastError = LastError,
            ViewerCount = Viewers.Count,
            Width = stream?.Width ?? 0,
            Height = stream?.Height ?? 0,
            HasAudio = stream?.HasAudio ?? false,
            VideoCodecId = stream?.VideoCodecId,
            BytesReceived = Source?.Relay?.BytesReceived ?? 0,
            PacketsLost = Source?.PacketsLost ?? 0,
            BytesSent = sent
        };
    }
}
