using System;

namespace CodeBrix.VideoEncoding.StreamServer.Paths;

/// <summary>
/// The settings of a path with every default filled in. Two that are equal behave alike, so a reload leaves the streams of
/// unchanged ones alone.
/// </summary>
internal sealed record PathSettings
{
    /// <summary>The name in the settings: a path, an expression after a tilde, or <c>all_others</c>.</summary>
    public string Name { get; init; }

    public PathKind Kind { get; init; }

    public string Source { get; init; }

    public string SourceFingerprint { get; init; }

    public bool OnDemand { get; init; }

    public TimeSpan StartTimeout { get; init; }

    public TimeSpan CloseAfter { get; init; }

    public int MaxReaders { get; init; }

    public bool OverridePublisher { get; init; }

    public bool SourceOverUdp { get; init; }

    public string Redirect { get; init; }

    public string Fallback { get; init; }

    public bool PublisherSetsAccess { get; init; }
}
