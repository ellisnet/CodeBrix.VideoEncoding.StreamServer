namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>What a stream comes from.</summary>
public enum StreamSourceKind
{
    /// <summary>Somebody sends it in over RTSP.</summary>
    Publisher = 0,

    /// <summary>Somebody sends it in over RTSP with encryption.</summary>
    SecurePublisher = 1,

    /// <summary>This server fetches it from another one.</summary>
    Fetched = 2,

    /// <summary>The application itself makes it, see <see cref="VideoStreamServer.AddStream" />.</summary>
    Application = 3
}
