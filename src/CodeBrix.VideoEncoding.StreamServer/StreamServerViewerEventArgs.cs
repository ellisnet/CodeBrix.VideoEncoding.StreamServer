using System;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>Somebody has begun or ended watching.</summary>
public sealed class StreamServerViewerEventArgs : EventArgs
{
    internal StreamServerViewerEventArgs(StreamServerViewer viewer)
    {
        Viewer = viewer;
    }

    /// <summary>The viewer, as it was then.</summary>
    public StreamServerViewer Viewer { get; }
}
