using System;

namespace CodeBrix.VideoEncoding.StreamServer.Paths;

/// <summary>Takes what <see cref="PathManager" /> has to tell.</summary>
internal interface IPathEvents
{
    void OnAvailable(StreamServerPath path);

    void OnUnavailable(StreamServerPath path);

    void OnNoLongerNeeded(StreamServerPath path);

    void OnJoined(StreamServerViewer viewer);

    void OnLeft(StreamServerViewer viewer);

    void OnMessage(StreamServerMessageLevel level, string text);

    /// <summary>Asks the application for a stream. Returns how long the viewer shall wait for it.</summary>
    TimeSpan Request(StreamRequestedEventArgs request);
}
