using System;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>One of several servers, for <see cref="StreamServerPicker" />.</summary>
public sealed class StreamServerNode
{
    /// <summary>Describes a server.</summary>
    /// <param name="apiAddress">
    /// Where its control API is, for example <c>http://10.0.0.5:9997</c>, or <c>https://video1.example.com/api</c> when an
    /// ASP.NET Core application offers it.
    /// </param>
    /// <param name="viewerAddress">
    /// How viewers reach it, for example <c>rtsp://video1.example.com:8554/{path}</c>. The picker does not use it itself.
    /// </param>
    /// <param name="userName">The user name for the control API, or null when none is needed.</param>
    /// <param name="password">The password for it.</param>
    /// <exception cref="ArgumentException">The address of the control API is not a web address.</exception>
    public StreamServerNode(string apiAddress, string viewerAddress, string userName = null, string password = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(apiAddress);
        ArgumentException.ThrowIfNullOrEmpty(viewerAddress);
        if (!Uri.TryCreate(apiAddress, UriKind.Absolute, out Uri address) || address.Scheme is not ("http" or "https"))
            throw new ArgumentException("An address that begins with https:// or http:// is expected.", nameof(apiAddress));
        ApiAddress = apiAddress;
        ViewerAddress = viewerAddress;
        UserName = userName;
        Password = password;
    }

    /// <summary>Where its control API is.</summary>
    public string ApiAddress { get; }

    /// <summary>How viewers reach it, with <c>{path}</c> for the path.</summary>
    public string ViewerAddress { get; }

    /// <summary>The user name for the control API, or null.</summary>
    public string UserName { get; }

    /// <summary>The password for the control API, or null.</summary>
    public string Password { get; }

    /// <summary>The address for viewers of one path.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The address.</returns>
    public string GetViewerAddress(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return ViewerAddress.Replace("{path}", path.Trim('/'), StringComparison.Ordinal);
    }
}
