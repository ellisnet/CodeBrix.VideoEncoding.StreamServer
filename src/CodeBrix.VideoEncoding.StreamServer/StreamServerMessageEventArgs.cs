using System;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>Something to write into a log.</summary>
public sealed class StreamServerMessageEventArgs : EventArgs
{
    internal StreamServerMessageEventArgs(StreamServerMessageLevel level, string text)
    {
        Level = level;
        Text = text;
    }

    /// <summary>How important it is.</summary>
    public StreamServerMessageLevel Level { get; }

    /// <summary>One or two sentences. Passwords and tokens are never in it.</summary>
    public string Text { get; }
}
