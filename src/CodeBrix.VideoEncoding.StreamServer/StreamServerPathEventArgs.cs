using System;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>Something happened with a path.</summary>
public sealed class StreamServerPathEventArgs : EventArgs
{
    internal StreamServerPathEventArgs(StreamServerPath path)
    {
        Path = path;
    }

    /// <summary>The path, as it was then.</summary>
    public StreamServerPath Path { get; }
}
