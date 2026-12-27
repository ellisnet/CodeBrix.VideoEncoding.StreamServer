using System;
using System.Net;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>Somebody wants to watch a path that has no stream at the moment.</summary>
public sealed class StreamRequestedEventArgs : EventArgs
{
    internal StreamRequestedEventArgs(string path, string query, string userName, IPEndPoint remoteEndPoint)
    {
        Path = path;
        Query = query;
        UserName = userName;
        RemoteEndPoint = remoteEndPoint;
    }

    /// <summary>The path.</summary>
    public string Path { get; }

    /// <summary>What the viewer wrote behind the question mark; can be empty, and can contain a token.</summary>
    public string Query { get; }

    /// <summary>The viewer's user name; empty without a login.</summary>
    public string UserName { get; }

    /// <summary>Where the viewer is.</summary>
    public IPEndPoint RemoteEndPoint { get; }

    /// <summary>
    /// Set it to let the viewer wait that long, at most one hour, for the stream that the application is starting now.
    /// Default zero: the viewer is told that there is nothing.
    /// </summary>
    public TimeSpan WaitFor { get; set; }
}
