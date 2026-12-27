using System;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>How media may travel with RTSP (setting <c>rtspTransports</c>). The client chooses one of them.</summary>
[Flags]
public enum StreamServerTransports
{
    /// <summary>Inside the RTSP connection. With <c>rtsps://</c> always, whatever is set here.</summary>
    Tcp = 1,

    /// <summary>In separate UDP packets.</summary>
    Udp = 2
}
