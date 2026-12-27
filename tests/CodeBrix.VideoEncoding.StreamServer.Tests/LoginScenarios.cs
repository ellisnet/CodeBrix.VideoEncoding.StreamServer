using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.Streaming.Core;
using SilverAssertions;
using Xunit;

namespace CodeBrix.VideoEncoding.StreamServer.Tests;

/// <summary>Who may publish and watch.</summary>
public sealed class LoginScenarios
{
    private static readonly StreamServerUser Camera = TestServer.User("camera", "c-secret", StreamServerAction.Publish);

    [Fact]
    public async Task nobody_may_do_anything_by_default()
    {
        //Arrange
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(TestServer.With());

        //Act
        Func<Task> publish = () => server.PublishAsync(source, "cam");
        Func<Task> watch = () => server.WatchAsync("cam");

        //Assert
        (await publish.Should().ThrowAsync<RtspConnectionException>()).Which.IsLoginRefused.Should().BeTrue();
        (await watch.Should().ThrowAsync<RtspConnectionException>()).Which.IsLoginRefused.Should().BeTrue();
    }

    [Fact]
    public async Task users_may_do_only_what_they_are_allowed_to()
    {
        //Arrange
        StreamServerUser guest = new StreamServerUser { User = "guest", Pass = StreamServerUser.HashPassword("g-secret") };
        guest.Permissions.Add(new StreamPermission(StreamServerAction.Read, "~^open"));
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(TestServer.With(Camera, guest));
        RtspPublisherOptions login = new RtspPublisherOptions { UserName = "camera", Password = "c-secret", AutoReconnect = false };
        await server.PublishAsync(source, "open1", login);
        await server.PublishAsync(source, "closed", login);

        //Act
        TestViewer viewer = await server.WatchAsync("open1", "guest", "g-secret");
        await viewer.SeeAsync();
        Func<Task> otherPath = () => server.WatchAsync("closed", "guest", "g-secret");
        Func<Task> wrongPassword = () => server.WatchAsync("open1", "guest", "c-secret");
        Func<Task> wrongAction = () => server.WatchAsync("open1", "camera", "c-secret");

        //Assert
        server.Server.GetViewers().Single().UserName.Should().Be("guest");
        await otherPath.Should().ThrowAsync<RtspConnectionException>();
        await wrongPassword.Should().ThrowAsync<RtspConnectionException>();
        await wrongAction.Should().ThrowAsync<RtspConnectionException>();
        await Wait.Until(() => server.Messages.Any(text => text.Contains("was refused: read on closed")), "the message about the refusal");
        string.Join('\n', server.Messages).Should().NotContain("secret");
    }

    [Fact]
    public async Task digest_logins_work_with_readable_passwords()
    {
        //Arrange
        StreamServerOptions options = TestServer.With(TestServer.User("me", "pass", StreamServerAction.Publish, StreamServerAction.Read));
        options.RtspAuthMethods = RtspLoginMethods.Digest;
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(options);

        //Act
        await server.PublishAsync(source, "cam", new RtspPublisherOptions { UserName = "me", Password = "pass", AutoReconnect = false });
        TestViewer viewer = await server.WatchAsync("cam", "me", "pass");
        Func<Task> wrong = () => server.WatchAsync("cam", "me", "other");

        //Assert
        await viewer.SeeAsync();
        await wrong.Should().ThrowAsync<RtspConnectionException>();
    }

    [Fact]
    public async Task a_publisher_decides_who_may_watch_and_learns_the_address()
    {
        //Arrange
        StreamServerOptions options = TestServer.With(Camera, TestServer.Anybody(StreamServerAction.Read));
        options.PathDefaults.PublisherSetsAccess = true;
        options.PublicHost = "video.example.com";
        options.PublicHttpAddress = "https://{host}/live/{path}";
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(options);

        //Act
        RtspPublisher publisher = await server.PublishAsync(source, "aquariumcam2", new RtspPublisherOptions
        {
            UserName = "camera", Password = "c-secret", AutoReconnect = false,
            ViewerAccess = ViewerAccess.Login("fish fan", "bubbles"), AllowUnencryptedViewerPassword = true
        });
        TestViewer viewer = await server.WatchAsync("aquariumcam2", "fish fan", "bubbles");
        await viewer.SeeAsync();
        Func<Task> nobody = () => server.WatchAsync("aquariumcam2");
        Func<Task> wrong = () => server.WatchAsync("aquariumcam2", "fish fan", "bubble");

        //Assert
        publisher.ViewerAddresses.Should().Equal("https://fish%20fan:{password}@video.example.com/live/aquariumcam2");
        server.Server.GetViewers().Single().UserName.Should().Be("fish fan");
        await nobody.Should().ThrowAsync<RtspConnectionException>("the rule for everybody does not count here");
        await wrong.Should().ThrowAsync<RtspConnectionException>();
    }

    [Fact]
    public async Task a_publisher_can_let_everybody_watch()
    {
        //Arrange
        StreamServerOptions options = TestServer.With(Camera);
        options.PathDefaults.PublisherSetsAccess = true;
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(options);

        //Act
        RtspPublisher publisher = await server.PublishAsync(
            source, "cam", new RtspPublisherOptions { UserName = "camera", Password = "c-secret", AutoReconnect = false, ViewerAccess = ViewerAccess.Anonymous });
        TestViewer viewer = await server.WatchAsync("cam");

        //Assert
        await viewer.SeeAsync();
        publisher.ViewerAddresses.Should().Equal(server.Http + "cam", server.Rtsp + "cam");
    }

    [Fact]
    public async Task a_publisher_cannot_decide_where_that_is_off()
    {
        //Arrange
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(TestServer.Open());

        //Act
        Func<Task> publish = () => server.PublishAsync(source, "cam", new RtspPublisherOptions { AutoReconnect = false, ViewerAccess = ViewerAccess.Anonymous });

        //Assert
        (await publish.Should().ThrowAsync<RtspConnectionException>()).Which.StatusCode.Should().Be(403);
    }

    [Fact]
    public async Task viewers_stay_while_a_publisher_is_away_for_a_moment()
    {
        //Arrange
        StreamServerOptions options = TestServer.Open();
        options.HoldViewers = TimeSpan.FromSeconds(20);
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(options);
        using TestProxy proxy = new TestProxy(server.Server.RtspEndPoint);
        await server.PublishAsync(source, "cam", through: proxy);
        TestViewer viewer = await server.WatchAsync("cam");
        await viewer.SeeAsync();

        //Act
        proxy.Cut();
        await Wait.Until(() => server.Events.Contains("unavailable cam"), "the loss");
        bool stayed = !viewer.Watching.IsCompleted;
        await server.PublishAsync(source, "cam");
        await viewer.SeeAsync(20);

        //Assert
        stayed.Should().BeTrue();
        viewer.WentBack.Should().BeFalse();
        server.Server.ViewerCount.Should().Be(1);
    }

    [Fact]
    public async Task a_stream_of_the_application_can_have_its_own_login()
    {
        //Arrange
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(TestServer.With());
        server.Server.AddStream("/mine/", source.Stream, ViewerAccess.Login("me", "secret"));

        //Act
        TestViewer viewer = await server.WatchAsync("mine", "me", "secret");
        Func<Task> wrong = () => server.WatchAsync("mine", "me", "wrong");

        //Assert
        await viewer.SeeAsync();
        await wrong.Should().ThrowAsync<RtspConnectionException>();
        server.Server.GetViewerAddresses("mine", "host.example", "me").Should().BeEmpty("the ports are open on this computer only");
        server.Server.GetViewerAddresses("mine", "localhost", "me").Should().Equal(
            $"http://me:{{password}}@localhost:{server.Server.WebmEndPoint.Port}/mine", $"rtsp://me:{{password}}@localhost:{server.Server.RtspEndPoint.Port}/mine");
    }

    [Fact]
    public async Task the_application_can_check_and_veto()
    {
        //Arrange
        List<string> asked = new List<string>();
        StreamServerOptions options = TestServer.With();
        options.AuthMethod = StreamServerAuthMethod.Application;
        options.AccessCheck = (access, _) =>
        {
            lock (asked) asked.Add($"{access.Action} {access.Path} {access.UserName} {access.IsAuthenticated}");
            if (access.UserName == "crash") throw new InvalidOperationException("No database.");
            return ValueTask.FromResult(access.Request.Password == "yes");
        };
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(options);
        server.Server.AddStream("cam", source.Stream);

        //Act
        TestViewer viewer = await server.WatchAsync("cam", "me", "yes");
        Func<Task> refused = () => server.WatchAsync("cam", "me", "no");
        Func<Task> crashed = () => server.WatchAsync("cam", "crash", "yes");

        //Assert
        await viewer.SeeAsync();
        await refused.Should().ThrowAsync<RtspConnectionException>();
        await crashed.Should().ThrowAsync<RtspConnectionException>();
        asked.Should().Contain("Read cam me False");
        await Wait.Until(() => server.Messages.Any(text => text.Contains("No database.")), "the message about the crash");
    }

    [Fact]
    public async Task viewers_leave_when_their_login_expires_if_that_is_wanted()
    {
        //Arrange
        using ViewingLinkSigner signer = ViewingLinkSigner.Create();
        StreamServerOptions options = TestServer.With();
        options.ViewingLinkPublicKeys.Add(signer.PublicKey);
        options.AuthDisconnectOnExpiry = true;
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(options);
        server.Server.AddStream("cam", source.Stream);
        server.Server.AddStream("other", source.Stream);

        //Act
        string shortLink = signer.CreateLink(server.Rtsp + "{path}", "cam", TimeSpan.FromSeconds(3), "ticket 17");
        string longLink = signer.CreateLink(server.Rtsp + "{path}", "cam", TimeSpan.FromHours(1));
        await using TestViewer first = await TestViewer.WatchAsync(shortLink);
        await using TestViewer second = await TestViewer.WatchAsync(longLink);
        await first.SeeAsync();
        string[] names = server.Server.GetViewers().Select(viewer => viewer.UserName).ToArray();
        Func<Task> otherPath = () => TestViewer.WatchAsync(longLink.Replace("/cam?", "/other?"));

        //Assert
        names.Should().Equal("ticket 17", string.Empty);
        await otherPath.Should().ThrowAsync<RtspConnectionException>();
        await Wait.For(first.Watching);
        await second.SeeAsync();
    }
}
