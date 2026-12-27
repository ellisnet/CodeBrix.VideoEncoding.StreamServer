using System;
using System.Collections.Concurrent;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.Streaming.Core;

namespace CodeBrix.VideoEncoding.StreamServer.Tests;

/// <summary>A small web server that stands for a login service or a token issuer.</summary>
internal sealed class TestWebServer : ILiveServerHandler, IAsyncDisposable
{
    private readonly HttpLiveServer server;

    public TestWebServer()
    {
        server = new HttpLiveServer(this, new LiveServerOptions { ListenAddress = System.Net.IPAddress.Loopback, Port = 0 });
        server.Start();
    }

    public string Address => $"http://{server.LocalEndPoint}";

    /// <summary>Gives status and text for a path and a body.</summary>
    public Func<string, string, (int Status, string Text)> Answer { get; set; } = (_, _) => (404, "{}");

    public ConcurrentQueue<string> Paths { get; } = new ConcurrentQueue<string>();

    public ValueTask<LiveServerReply> AnswerAsync(LiveServerRequest request, CancellationToken cancellationToken)
    {
        Paths.Enqueue(request.Path);
        (int status, string text) = Answer(request.Path, Encoding.UTF8.GetString(request.Body.Span));
        return ValueTask.FromResult(LiveServerReply.Content(status, "application/json", Encoding.UTF8.GetBytes(text)));
    }

    public ValueTask DisposeAsync() => server.DisposeAsync();
}
