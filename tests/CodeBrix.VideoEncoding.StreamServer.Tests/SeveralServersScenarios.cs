using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.Streaming.Core;
using SilverAssertions;
using Xunit;

namespace CodeBrix.VideoEncoding.StreamServer.Tests;

/// <summary>One server that takes the stream in, and others that fetch it there and pass it on to many viewers.</summary>
public sealed class SeveralServersScenarios
{
    [Fact]
    public async Task viewers_of_two_replicas_stay_while_the_origin_restarts()
    {
        //Arrange
        await using TestSource source = new TestSource();
        StreamServerOptions originOptions = TestServer.With(
            TestServer.User("replica", "r", StreamServerAction.Read), TestServer.User("camera", "c", StreamServerAction.Publish));
        TestServer origin = await TestServer.StartAsync(originOptions);
        IPEndPoint originPort = origin.Server.RtspEndPoint;
        await using TestServer one = await TestServer.StartAsync(Replica(originPort, onDemand: false));
        await using TestServer two = await TestServer.StartAsync(Replica(originPort, onDemand: true));
        await using RtspPublisher publisher = new RtspPublisher(source.Stream, $"rtsp://{originPort}/cam", new RtspPublisherOptions
        {
            UserName = "camera", Password = "c", ReconnectDelay = TimeSpan.FromMilliseconds(100), MaxReconnectDelay = TimeSpan.FromMilliseconds(200)
        });
        publisher.Start();
        await Wait.Until(() => one.IsAvailable("cam"), "the first replica to have the stream");

        //Act
        TestViewer[] viewers = await Task.WhenAll(Enumerable.Range(0, 36).Select(i => (i % 2 == 0 ? one : two).WatchAsync("cam")));
        await Task.WhenAll(viewers.Select(viewer => viewer.SeeAsync()));
        int viewersAtOrigin = origin.Server.ViewerCount;
        await origin.DisposeAsync();
        await Wait.Until(() => !one.IsAvailable("cam") && !two.IsAvailable("cam"), "the loss");
        int stayed = viewers.Count(viewer => !viewer.Watching.IsCompleted);
        originOptions.RtspAddress = originPort.ToString();
        await using TestServer originAgain = await TestServer.StartAsync(originOptions);
        await Wait.Until(() => one.IsAvailable("cam") && two.IsAvailable("cam"), "the return");
        await Task.WhenAll(viewers.Select(viewer => viewer.SeeAsync(20)));

        //Assert
        viewersAtOrigin.Should().Be(2);
        stayed.Should().Be(36);
        viewers.Should().NotContain(viewer => viewer.WentBack);
        one.Server.ViewerCount.Should().Be(18);
        one.Messages.Count(text => text.Contains("cannot be fetched")).Should().BeLessThan(5, "a failure is news only once");
        one.Server.GetPaths().Single().SourceKind.Should().Be(StreamSourceKind.Fetched);
    }

    [Fact]
    public async Task a_group_of_paths_is_fetched_on_demand_and_let_go()
    {
        //Arrange
        await using TestSource source = new TestSource();
        await using TestServer origin = await TestServer.StartAsync(TestServer.Open());
        origin.Server.AddStream("yard/7", source.Stream);
        StreamServerOptions options = TestServer.Open();
        options.Paths.Clear();
        options.Paths["~^y([0-9])$"] = new PathOptions
        {
            Source = origin.Rtsp + "yard/$G1", SourceOnDemand = true,
            SourceOnDemandStartTimeout = TimeSpan.FromSeconds(3), SourceOnDemandCloseAfter = TimeSpan.FromMilliseconds(300)
        };
        await using TestServer replica = await TestServer.StartAsync(options);

        //Act
        int before = origin.Server.ViewerCount;
        TestViewer viewer = await replica.WatchAsync("y7");
        await viewer.SeeAsync();
        int during = origin.Server.ViewerCount;
        await viewer.DisposeAsync();
        await Wait.Until(() => origin.Server.ViewerCount == 0, "the origin to be let go");
        Func<Task> missing = () => replica.WatchAsync("y8");

        //Assert
        before.Should().Be(0);
        during.Should().Be(1);
        (await missing.Should().ThrowAsync<RtspConnectionException>()).Which.StatusCode.Should().Be(404);
        await Wait.Until(() => replica.Server.GetPaths().Count == 0, "the paths to be forgotten");
    }

    [Fact]
    public async Task PickAsync_finds_the_server_with_the_most_room()
    {
        //Arrange
        await using TestSource source = new TestSource();
        StreamServerOptions small = TestServer.Open();
        small.MaxViewers = 2;
        StreamServerOptions large = TestServer.Open();
        large.MaxViewers = 4;
        await using TestServer first = await TestServer.StartAsync(small);
        await using TestServer second = await TestServer.StartAsync(large);
        await using TestServer withoutStream = await TestServer.StartAsync(TestServer.Open());
        await using TestServer closed = await TestServer.StartAsync(TestServer.With());
        TestServer away = await TestServer.StartAsync(TestServer.Open());
        string awayApi = away.Api;
        await away.DisposeAsync();
        first.Server.AddStream("cam", source.Stream);
        second.Server.AddStream("cam", source.Stream);
        withoutStream.Server.AddStream("other", source.Stream);
        StreamServerNode[] nodes =
        [
            new StreamServerNode(awayApi, "rtsp://away/{path}"), new StreamServerNode(closed.Api, "rtsp://closed/{path}", "me", "wrong"),
            new StreamServerNode(first.Api, "rtsp://first/{path}"), new StreamServerNode(second.Api, "rtsp://second/{path}")
        ];

        //Act
        using StreamServerPicker picker = new StreamServerPicker(nodes, TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(1));
        List<string> picked = new List<string>();
        for (int i = 0; i < 7; i++) picked.Add((await Wait.For(picker.PickAsync("cam", TestContext.Current.CancellationToken)))?.GetViewerAddress("/cam"));

        //Assert
        picked.Count(address => address == "rtsp://first/cam").Should().Be(2);
        picked.Count(address => address == "rtsp://second/cam").Should().Be(4);
        picked[6].Should().BeNull("everything is full");
    }

    private static StreamServerOptions Replica(IPEndPoint origin, bool onDemand)
    {
        StreamServerOptions options = TestServer.With(TestServer.Anybody(StreamServerAction.Read));
        options.HoldViewers = TimeSpan.FromSeconds(30);
        options.Paths.Clear();
        options.Paths["cam"] = new PathOptions { Source = $"rtsp://replica:r@{origin}/cam", SourceOnDemand = onDemand };
        return options;
    }
}
