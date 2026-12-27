using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.Streaming.Core;
using Xunit;

namespace CodeBrix.VideoEncoding.StreamServer.Tests;

/// <summary>A server on free ports of this computer, and what it says.</summary>
internal sealed class TestServer : IAsyncDisposable
{
    private readonly List<IAsyncDisposable> guests = new List<IAsyncDisposable>();

    private TestServer(VideoStreamServer server)
    {
        Server = server;
        server.Message += (_, e) => Messages.Enqueue($"{e.Level}: {e.Text}");
        server.StreamAvailable += (_, e) => Events.Enqueue("available " + e.Path.Name);
        server.StreamUnavailable += (_, e) => Events.Enqueue("unavailable " + e.Path.Name);
        server.StreamNoLongerNeeded += (_, e) => Events.Enqueue("no longer needed " + e.Path.Name);
        server.ViewerJoined += (_, e) => Events.Enqueue("joined " + e.Viewer.Path);
        server.ViewerLeft += (_, e) => Events.Enqueue("left " + e.Viewer.Path);
    }

    public VideoStreamServer Server { get; }

    public ConcurrentQueue<string> Messages { get; } = new ConcurrentQueue<string>();

    public ConcurrentQueue<string> Events { get; } = new ConcurrentQueue<string>();

    public string Rtsp => $"rtsp://{Server.RtspEndPoint}/";

    public string Http => $"http://{Server.WebmEndPoint}/";

    public string Api => $"http://{Server.ApiEndPoint}/";

    /// <summary>Everybody may do everything on every path; nothing is slow.</summary>
    public static StreamServerOptions Open() => With(Anybody(StreamServerAction.Publish, StreamServerAction.Read, StreamServerAction.Api, StreamServerAction.Metrics));

    public static StreamServerOptions With(params StreamServerUser[] users)
    {
        StreamServerOptions options = new StreamServerOptions
        {
            RtspAddress = "127.0.0.1:0",
            RtspsAddress = "127.0.0.1:0",
            RtpAddress = ":0",
            RtcpAddress = ":0",
            Webm = true,
            WebmAddress = "127.0.0.1:0",
            Api = true,
            ApiAddress = "127.0.0.1:0",
            HoldViewers = TimeSpan.Zero,
            MaxLoginDelay = TimeSpan.Zero
        };
        foreach (StreamServerUser user in users) options.AuthInternalUsers.Add(user);
        options.Paths["all_others"] = new PathOptions();
        return options;
    }

    public static StreamServerUser Anybody(params StreamServerAction[] actions) => User("any", null, actions);

    public static StreamServerUser User(string name, string password, params StreamServerAction[] actions)
    {
        StreamServerUser user = new StreamServerUser { User = name, Pass = password };
        foreach (StreamServerAction action in actions) user.Permissions.Add(new StreamPermission(action));
        return user;
    }

    public static async Task<TestServer> StartAsync(StreamServerOptions options)
    {
        TestServer server = new TestServer(new VideoStreamServer(options));
        await Wait.For(server.Server.StartAsync(TestContext.Current.CancellationToken));
        return server;
    }

    /// <summary>Sends a stream in, and waits until it can be watched.</summary>
    public async Task<RtspPublisher> PublishAsync(TestSource source, string path, RtspPublisherOptions options = null, string scheme = "rtsp", TestProxy through = null)
    {
        string address = through != null ? $"rtsp://{through.EndPoint}/{path}" : scheme == "rtsp" ? Rtsp + path : $"rtsps://{Server.RtspsEndPoint}/{path}";
        RtspPublisher publisher = new RtspPublisher(source.Stream, address, options ?? new RtspPublisherOptions { AutoReconnect = false });
        guests.Add(publisher);
        publisher.Start();
        await Wait.Until(() => IsAvailable(path) || publisher.State == RtspPublisherState.Failed, path + " to begin");
        if (publisher.State == RtspPublisherState.Failed) throw publisher.LastError;
        return publisher;
    }

    public bool IsAvailable(string path) => Server.GetPaths().Any(known => known.Name == path && known.IsAvailable);

    public async Task<TestViewer> WatchAsync(string path, string userName = null, string password = null, bool udp = false)
    {
        TestViewer viewer = await TestViewer.WatchAsync(Rtsp + path, userName, password, udp: udp);
        lock (guests) guests.Add(viewer);
        return viewer;
    }

    public async ValueTask DisposeAsync()
    {
        await Task.WhenAll(guests.Select(guest => Wait.For(guest.DisposeAsync().AsTask())));
        await Wait.For(Server.DisposeAsync().AsTask());
    }
}
