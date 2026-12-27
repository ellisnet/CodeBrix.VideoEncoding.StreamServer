using CodeBrix.VideoEncoding.Streaming.Core;

namespace CodeBrix.VideoEncoding.StreamServer.Paths;

/// <summary>What came of somebody's wish to watch.</summary>
internal sealed class JoinResult
{
    public static readonly JoinResult Full = new JoinResult { IsFull = true };

    public static readonly JoinResult Nothing = new JoinResult();

    public bool IsFull { get; private init; }

    /// <summary>The stream, or null.</summary>
    public LiveStream Stream { get; init; }

    public ViewerEntry Entry { get; init; }
}
