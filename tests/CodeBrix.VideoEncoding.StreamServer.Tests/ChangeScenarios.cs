using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.Streaming.Core;
using SilverAssertions;
using Xunit;

namespace CodeBrix.VideoEncoding.StreamServer.Tests;

/// <summary>Streams that break off, other settings, and the end.</summary>
public sealed class ChangeScenarios
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task a_second_publisher_takes_over_unless_that_is_off(bool mayOverride)
    {
        //Arrange
        StreamServerOptions options = TestServer.Open();
        options.PathDefaults.OverridePublisher = mayOverride;
        options.HoldViewers = TimeSpan.FromSeconds(20);
        await using TestSource one = new TestSource();
        await using TestSource two = new TestSource();
        await using TestServer server = await TestServer.StartAsync(options);
        RtspPublisher first = await server.PublishAsync(one, "cam");
        TestViewer viewer = await server.WatchAsync("cam");
        await viewer.SeeAsync();
        Guid source = server.Server.GetPaths().Single(path => path.Name == "cam").SourceId;

        //Act
        RtspPublisher second = new RtspPublisher(two.Stream, server.Rtsp + "cam", new RtspPublisherOptions { AutoReconnect = false });
        await using RtspPublisher leaving = second;
        second.Start();
        if (mayOverride) await Wait.Until(() => server.IsAvailable("cam") && server.Server.GetPaths().Single(path => path.Name == "cam").SourceId != source, "the second one");
        else await Wait.Until(() => second.State == RtspPublisherState.Failed, "the refusal");

        //Assert
        await viewer.SeeAsync(20);
        viewer.WentBack.Should().BeFalse();
        if (mayOverride) await Wait.Until(() => first.State == RtspPublisherState.Failed, "the first one to be disconnected");
        else second.LastError.StatusCode.Should().Be(409);
    }

    [Fact]
    public async Task viewers_are_disconnected_when_the_publisher_says_goodbye_or_stays_away()
    {
        //Arrange
        StreamServerOptions options = TestServer.Open();
        options.HoldViewers = TimeSpan.FromMilliseconds(400);
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(options);
        RtspPublisher polite = await server.PublishAsync(source, "polite");
        using TestProxy proxy = new TestProxy(server.Server.RtspEndPoint);
        await server.PublishAsync(source, "rude", through: proxy);
        TestViewer first = await server.WatchAsync("polite");
        TestViewer second = await server.WatchAsync("rude");
        await first.SeeAsync();
        await second.SeeAsync();

        //Act
        await Wait.For(polite.StopAsync());
        proxy.Cut();

        //Assert
        await Wait.For(first.Watching);
        await Wait.For(second.Watching);
        await Wait.Until(() => server.Server.ViewerCount == 0, "the places to be free");
        await Wait.Until(() => server.Server.GetPaths().Count == 0, "the paths to be forgotten");
    }

    [Fact]
    public async Task ReloadAsync_disturbs_only_those_who_are_concerned()
    {
        //Arrange
        StreamServerUser guest = TestServer.User("guest", "g", StreamServerAction.Read);
        StreamServerUser other = TestServer.User("other", "o", StreamServerAction.Read);
        StreamServerOptions options = TestServer.With(guest, other);
        options.Paths["changed"] = new PathOptions();
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(options);
        server.Server.AddStream("changed", source.Stream);
        server.Server.AddStream("same", source.Stream);
        TestViewer onChanged = await server.WatchAsync("changed", "guest", "g");
        TestViewer stays = await server.WatchAsync("same", "guest", "g");
        TestViewer noLongerAllowed = await server.WatchAsync("same", "other", "o");
        await stays.SeeAsync();
        await onChanged.SeeAsync();
        await noLongerAllowed.SeeAsync();
        IPEndPoint port = server.Server.RtspEndPoint;

        //Act
        options.AuthInternalUsers.Remove(other);
        options.Paths["changed"].Source = "redirect";
        options.Paths["changed"].SourceRedirect = "/same";
        options.Paths["all_others"].MaxReaders = 5;
        await Wait.For(server.Server.ReloadAsync(options, Token));

        //Assert
        await Wait.For(onChanged.Watching);
        await Wait.For(noLongerAllowed.Watching);
        await stays.SeeAsync(20);
        server.Server.RtspEndPoint.Should().Be(port);
        await (await server.WatchAsync("changed", "guest", "g")).SeeAsync();
        server.Server.GetViewers().Select(viewer => viewer.Path).Should().Equal("same", "same");
    }

    [Fact]
    public async Task ReloadAsync_keeps_the_old_settings_when_the_new_ones_are_wrong()
    {
        //Arrange
        await using TestSource source = new TestSource();
        await using TestServer blocker = await TestServer.StartAsync(TestServer.Open());
        StreamServerOptions options = TestServer.Open();
        await using TestServer server = await TestServer.StartAsync(options);
        server.Server.AddStream("cam", source.Stream);
        TestViewer viewer = await server.WatchAsync("cam");

        //Act
        options.Paths["bad"] = new PathOptions { Source = "gopher://x" };
        Func<Task> wrongSetting = () => server.Server.ReloadAsync(options, Token);
        await wrongSetting.Should().ThrowAsync<StreamServerSettingsException>();
        options.Paths.Remove("bad");
        options.WebmAddress = blocker.Server.WebmEndPoint.ToString();
        Func<Task> usedPort = () => server.Server.ReloadAsync(options, Token);
        await usedPort.Should().ThrowAsync<IOException>();

        //Assert
        await viewer.SeeAsync();
        server.Server.WebmEndPoint.Should().NotBeNull();
        using HttpClient web = new HttpClient();
        (await Wait.For(web.GetAsync(server.Http + "nothing", Token))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task viewers_and_publishers_can_be_disconnected()
    {
        //Arrange
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(TestServer.Open());
        await server.PublishAsync(source, "cam");
        TestViewer first = await server.WatchAsync("cam");
        TestViewer second = await server.WatchAsync("cam");
        await first.SeeAsync();
        await second.SeeAsync();

        //Act
        bool isDisconnected = server.Server.DisconnectViewer(server.Server.GetViewers()[0].Id);
        await Wait.For(first.Watching);
        await second.SeeAsync();
        bool isPublisherDisconnected = server.Server.DisconnectPublisher("cam");
        await Wait.For(second.Watching);

        //Assert
        isDisconnected.Should().BeTrue();
        isPublisherDisconnected.Should().BeTrue();
        server.Server.DisconnectViewer(Guid.NewGuid()).Should().BeFalse();
        server.Server.DisconnectPublisher("cam").Should().BeFalse();
    }

    [Fact]
    public async Task StopAsync_ends_everything_for_good()
    {
        //Arrange
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(TestServer.Open());
        server.Server.AddStream("cam", source.Stream);
        TestViewer viewer = await server.WatchAsync("cam");

        //Act
        await Wait.For(server.Server.StopAsync());
        await Wait.For(server.Server.StopAsync());
        Func<Task> again = () => server.Server.StartAsync(Token);

        //Assert
        await Wait.For(viewer.Watching);
        server.Server.IsRunning.Should().BeFalse();
        server.Server.RtspEndPoint.Should().BeNull();
        await again.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task StartAsync_names_the_port_that_is_in_use()
    {
        //Arrange
        await using TestServer first = await TestServer.StartAsync(TestServer.Open());
        StreamServerOptions options = TestServer.Open();
        options.RtspAddress = first.Server.RtspEndPoint.ToString();

        //Act
        await using VideoStreamServer second = new VideoStreamServer(options);
        Func<Task> start = () => second.StartAsync(Token);

        //Assert
        (await start.Should().ThrowAsync<IOException>()).Which.Message.Should().Contain(first.Server.RtspEndPoint.Port.ToString());
    }
}
