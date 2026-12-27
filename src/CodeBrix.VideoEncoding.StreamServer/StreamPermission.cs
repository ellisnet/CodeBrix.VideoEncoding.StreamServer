using System;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>One thing somebody may do, everywhere or on some paths.</summary>
public sealed class StreamPermission
{
    /// <summary>Creates a permission.</summary>
    /// <param name="action">What is allowed.</param>
    /// <param name="path">
    /// For <see cref="StreamServerAction.Publish" /> and <see cref="StreamServerAction.Read" />: the path, a regular
    /// expression after a tilde (<c>~^cam</c>), or null or empty for every path.
    /// </param>
    public StreamPermission(StreamServerAction action, string path = null)
    {
        if (!Enum.IsDefined(action)) throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown action.");
        Action = action;
        Path = path ?? string.Empty;
    }

    /// <summary>What is allowed.</summary>
    public StreamServerAction Action { get; }

    /// <summary>Where it is allowed; empty means everywhere.</summary>
    public string Path { get; }
}
