namespace CodeBrix.VideoEncoding.StreamServer.Settings;

/// <summary>What is offered at a port of the server's own.</summary>
internal enum ListenerKind
{
    Rtsp = 0,
    Rtsps = 1,
    Webm = 2,
    Api = 3
}
