using System;
using System.Net;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.Streaming.Core;
using CodeBrix.VideoEncoding.StreamServer.Settings;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>An open port of the server.</summary>
internal sealed class RunningListener
{
    private readonly RtspLiveServer rtsp;
    private readonly HttpLiveServer http;

    private RunningListener(Listener settings, RtspLiveServer rtsp, HttpLiveServer http)
    {
        Settings = settings;
        this.rtsp = rtsp;
        this.http = http;
    }

    public Listener Settings { get; }

    public IPEndPoint EndPoint => rtsp == null ? http.LocalEndPoint : rtsp.LocalEndPoint;

    /// <exception cref="System.Net.Sockets.SocketException">The port cannot be opened.</exception>
    public static RunningListener Start(Listener settings, Func<ListenerKind, ILiveServerHandler> getHandler)
    {
        ILiveServerHandler handler = getHandler(settings.Kind);
        if (settings.Kind is ListenerKind.Rtsp or ListenerKind.Rtsps)
        {
            RtspLiveServer server = new RtspLiveServer(handler, settings.Options);
            server.Start();
            return new RunningListener(settings, server, null);
        }

        HttpLiveServer httpServer = new HttpLiveServer(handler, settings.Options);
        httpServer.Start();
        return new RunningListener(settings, null, httpServer);
    }

    public async Task StopAsync()
    {
        if (rtsp != null) await rtsp.DisposeAsync().ConfigureAwait(false);
        else await http.DisposeAsync().ConfigureAwait(false);
    }
}
