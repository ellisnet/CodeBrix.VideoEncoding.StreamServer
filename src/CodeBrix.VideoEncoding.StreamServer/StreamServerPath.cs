using System;
using System.Net;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>A path and its stream, as it was at one moment.</summary>
public sealed class StreamServerPath
{
    internal StreamServerPath()
    {
    }

    /// <summary>The path, for example <c>cam</c>.</summary>
    public string Name { get; internal init; }

    /// <summary>The entry in the settings that it comes from: the same name, an expression, or <c>all_others</c>.</summary>
    public string SettingsName { get; internal init; }

    /// <summary>Whether pictures are arriving, so that somebody could watch now.</summary>
    public bool IsAvailable { get; internal init; }

    /// <summary>Since when, or null.</summary>
    public DateTimeOffset? AvailableSince { get; internal init; }

    /// <summary>What sends or fetches the stream; null while there is nothing.</summary>
    public StreamSourceKind? SourceKind { get; internal init; }

    /// <summary>Identifies this source; another one after it has another value.</summary>
    public Guid SourceId { get; internal init; }

    /// <summary>The user name of the publisher; empty without a login or for other sources.</summary>
    public string PublisherName { get; internal init; }

    /// <summary>Where the stream comes from, or null.</summary>
    public IPEndPoint SourceEndPoint { get; internal init; }

    /// <summary>What went wrong last while fetching the stream, or null.</summary>
    public string LastError { get; internal init; }

    /// <summary>How many are watching, including those who are about to.</summary>
    public int ViewerCount { get; internal init; }

    /// <summary>The width of the pictures, or 0.</summary>
    public int Width { get; internal init; }

    /// <summary>The height of the pictures, or 0.</summary>
    public int Height { get; internal init; }

    /// <summary>Whether there is sound.</summary>
    public bool HasAudio { get; internal init; }

    /// <summary>How much this source has sent.</summary>
    public long BytesReceived { get; internal init; }

    /// <summary>How many packets of this source were lost on the way.</summary>
    public long PacketsLost { get; internal init; }

    /// <summary>How much was sent to all viewers.</summary>
    public long BytesSent { get; internal init; }

    internal string VideoCodecId { get; init; }

    internal bool IsSourceUdp { get; init; }

    internal string PublisherAgent { get; init; }

    internal string PublisherQuery { get; init; }

    internal DateTimeOffset SourceSince { get; init; }

    internal bool IsSourceExpected { get; init; }
}
