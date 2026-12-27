using System;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>
/// The settings of one path, or of a group of paths. What is null is taken from
/// <see cref="StreamServerOptions.PathDefaults" />, and what is null there has the default named here.
/// </summary>
public sealed class PathOptions
{
    /// <summary>
    /// Where the stream comes from (<c>source</c>). <c>publisher</c> (the default): somebody sends it in, over RTSP or with
    /// <see cref="VideoStreamServer.AddStream" />. An <c>rtsp://</c> or <c>rtsps://</c> address: this server fetches it
    /// there. <c>redirect</c>: viewers are sent to <see cref="SourceRedirect" />.
    /// </summary>
    /// <remarks>
    /// In an address, <c>$G1</c>, <c>$G2</c> ... stand for the groups of the path's regular expression, and
    /// <c>$MTX_QUERY</c> for what the first viewer wrote behind the question mark.
    /// </remarks>
    public string Source { get; set; }

    /// <summary>
    /// The SHA-256 fingerprint of the certificate to accept from an <c>rtsps://</c> source, for a server with a certificate
    /// of its own making (<c>sourceFingerprint</c>).
    /// </summary>
    public string SourceFingerprint { get; set; }

    /// <summary>Whether the source is fetched only while somebody watches (<c>sourceOnDemand</c>). Default false.</summary>
    public bool? SourceOnDemand { get; set; }

    /// <summary>
    /// How long a viewer waits for a source that is fetched on demand (<c>sourceOnDemandStartTimeout</c>). Default 10 seconds.
    /// </summary>
    public TimeSpan? SourceOnDemandStartTimeout { get; set; }

    /// <summary>
    /// How long a source that is fetched on demand is kept after the last viewer has gone (<c>sourceOnDemandCloseAfter</c>).
    /// Default 10 seconds.
    /// </summary>
    public TimeSpan? SourceOnDemandCloseAfter { get; set; }

    /// <summary>The most viewers at one time (<c>maxReaders</c>). 0 (the default) means no limit.</summary>
    public int? MaxReaders { get; set; }

    /// <summary>
    /// Whether somebody who publishes may take the place of somebody who is publishing already (<c>overridePublisher</c>).
    /// Default true. Where <see cref="PublisherSetsAccess" /> is on, only the same user may.
    /// </summary>
    public bool? OverridePublisher { get; set; }

    /// <summary>Whether to fetch the source over UDP instead of TCP (<c>rtspTransport: udp</c>). Default false.</summary>
    public bool? SourceOverUdp { get; set; }

    /// <summary>
    /// With the source <c>redirect</c>: where viewers are sent (<c>sourceRedirect</c>), another path (<c>/other</c>) or a
    /// complete address.
    /// </summary>
    public string SourceRedirect { get; set; }

    /// <summary>Where viewers are sent when there is no stream (<c>fallback</c>), another path or a complete address.</summary>
    public string Fallback { get; set; }

    /// <summary>
    /// Whether the publisher decides who may watch its stream (<c>publisherSetsAccess</c>, an addition of this server).
    /// Default false. A publisher can then let everybody watch, or name a user name and password for its viewers.
    /// </summary>
    /// <remarks>
    /// Its decision holds for this one path, for watching only, and as long as it publishes. Users with a login of their own
    /// and the permission to watch keep it. It needs <c>rtspAuthMethods: [basic]</c>.
    /// </remarks>
    public bool? PublisherSetsAccess { get; set; }

    internal PathOptions Copy() => (PathOptions)MemberwiseClone();
}
