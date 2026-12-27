using System;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.Streaming.Core;
using CodeBrix.VideoEncoding.StreamServer.Settings;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>Passes the requests of one port to the server.</summary>
internal sealed class ServerHandler : ILiveServerHandler
{
    private readonly Func<ListenerKind, LiveServerRequest, CancellationToken, Task<LiveServerReply>> answer;
    private readonly ListenerKind kind;

    public ServerHandler(ListenerKind kind, Func<ListenerKind, LiveServerRequest, CancellationToken, Task<LiveServerReply>> answer)
    {
        this.kind = kind;
        this.answer = answer;
    }

    public ValueTask<LiveServerReply> AnswerAsync(LiveServerRequest request, CancellationToken cancellationToken) =>
        new ValueTask<LiveServerReply>(answer(kind, request, cancellationToken));
}
