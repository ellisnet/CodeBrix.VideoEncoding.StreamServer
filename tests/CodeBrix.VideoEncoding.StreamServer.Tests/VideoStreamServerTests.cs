using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.Streaming.Core;
using SilverAssertions;
using Xunit;

namespace CodeBrix.VideoEncoding.StreamServer.Tests;

public sealed class VideoStreamServerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task one_stream_in_goes_to_viewers_over_rtsp_and_http(bool udp)
    {
        //Arrange
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(TestServer.Open());
        await server.PublishAsync(source, "floor1/cam", new RtspPublisherOptions { UseUdp = udp, AutoReconnect = false });

        //Act
        TestViewer first = await server.WatchAsync("floor1/cam", udp: udp);
        TestViewer second = await server.WatchAsync("floor1/cam");
        using HttpClient web = new HttpClient();
        using HttpResponseMessage page = await Wait.For(web.GetAsync(server.Http + "floor1/cam", HttpCompletionOption.ResponseHeadersRead, Token));
        byte[] start = new byte[4000];
        await (await page.Content.ReadAsStreamAsync(Token)).ReadExactlyAsync(start, Token);
        await first.SeeAsync(20);
        await second.SeeAsync(20);

        //Assert
        page.StatusCode.Should().Be(HttpStatusCode.OK);
        page.Content.Headers.ContentType.MediaType.Should().Be("video/webm");
        start.Take(4).Should().Equal(0x1A, 0x45, 0xDF, 0xA3);
        server.Server.ViewerCount.Should().Be(3);
        server.Server.GetViewers().Select(viewer => viewer.Protocol).Should().Equal("rtsp", "rtsp", "http");
        StreamServerPath path = server.Server.GetPaths().Single(known => known.Name == "floor1/cam");
        path.SettingsName.Should().Be("all_others");
        path.Width.Should().Be(320);
        path.HasAudio.Should().BeTrue();
        path.BytesReceived.Should().BeGreaterThan(1000);
        path.BytesSent.Should().BeGreaterThan(1000);
    }

    [Fact]
    public async Task publishing_and_watching_over_rtsps_works()
    {
        //Arrange
        using X509Certificate2 certificate = TestCertificate.Create();
        StreamServerOptions options = TestServer.Open();
        options.RtspEncryption = StreamServerEncryption.Strict;
        options.RtspCertificate = ServerCertificate.FromCertificate(certificate);
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(options);

        //Act
        await server.PublishAsync(source, "cam", new RtspPublisherOptions { AutoReconnect = false, ServerCertificateCheck = (_, _, _, _) => true }, "rtsps");
        await using TestViewer viewer = await TestViewer.WatchAsync($"rtsps://{server.Server.RtspsEndPoint}/cam", fingerprint: TestCertificate.Fingerprint(certificate));
        await viewer.SeeAsync();

        //Assert
        server.Server.RtspEndPoint.Should().BeNull();
        server.Server.GetViewers().Single().Protocol.Should().Be("rtsps");
        server.Server.GetPaths().Single().SourceKind.Should().Be(StreamSourceKind.SecurePublisher);
    }

    [Fact]
    public async Task places_are_limited_for_a_path_and_for_the_server()
    {
        //Arrange
        StreamServerOptions options = TestServer.Open();
        options.MaxViewers = 3;
        options.Paths["small"] = new PathOptions { MaxReaders = 1 };
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(options);
        await server.PublishAsync(source, "small");
        await server.PublishAsync(source, "large");

        //Act
        TestViewer first = await server.WatchAsync("small");
        await first.SeeAsync();
        Func<Task> tooManyHere = () => server.WatchAsync("small");
        (await tooManyHere.Should().ThrowAsync<RtspConnectionException>()).Which.StatusCode.Should().Be(503);
        await server.WatchAsync("large");
        await server.WatchAsync("large");
        Func<Task> tooMany = () => server.WatchAsync("large");
        (await tooMany.Should().ThrowAsync<RtspConnectionException>()).Which.StatusCode.Should().Be(503);
        await first.DisposeAsync();
        await Wait.Until(() => server.Server.ViewerCount == 2, "the free place");

        //Assert
        await (await server.WatchAsync("small")).SeeAsync();
    }

    [Fact]
    public async Task the_application_can_start_a_stream_when_somebody_asks()
    {
        //Arrange
        StreamServerOptions options = TestServer.Open();
        options.PathDefaults.SourceOnDemandCloseAfter = TimeSpan.FromMilliseconds(100);
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(options);
        server.Server.StreamRequested += (_, e) =>
        {
            if (e.Path != "wanted") return;
            e.WaitFor = TimeSpan.FromSeconds(10);
            _ = Task.Run(() => server.Server.AddStream("wanted", source.Stream));
        };

        //Act
        TestViewer viewer = await server.WatchAsync("wanted?x=1");
        await viewer.SeeAsync();
        Func<Task> other = () => server.WatchAsync("unwanted");

        //Assert
        (await other.Should().ThrowAsync<RtspConnectionException>()).Which.StatusCode.Should().Be(404);
        server.Server.GetPaths().Single(path => path.Name == "wanted").SourceKind.Should().Be(StreamSourceKind.Application);
        await viewer.DisposeAsync();
        await Wait.Until(() => server.Events.Contains("no longer needed wanted"), "the news that nobody watches");
        server.Server.RemoveStream("wanted").Should().BeTrue();
        server.Server.RemoveStream("wanted").Should().BeFalse();
        source.Stream.IsCompleted.Should().BeFalse("it is the application's own");
        server.Events.Should().ContainInOrder("available wanted", "joined wanted", "left wanted", "no longer needed wanted");
    }

    [Fact]
    public async Task viewers_are_sent_elsewhere_by_redirect_and_fallback()
    {
        //Arrange
        StreamServerOptions options = TestServer.Open();
        options.Paths["moved"] = new PathOptions { Source = "redirect", SourceRedirect = "/cam" };
        options.Paths["~^empty(.)$"] = new PathOptions { Fallback = "/$G1" };
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(options);
        await server.PublishAsync(source, "cam");
        await server.PublishAsync(source, "7");

        //Act
        TestViewer moved = await server.WatchAsync("moved");
        TestViewer fallback = await server.WatchAsync("empty7");
        await moved.SeeAsync();
        await fallback.SeeAsync();
        using HttpClient web = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        using HttpResponseMessage answer = await Wait.For(web.GetAsync(server.Http + "moved", Token));
        LiveServerReply mounted = await Wait.For(server.Server.AnswerWatchAsync(Request("GET", "/live/moved"), "moved", Token));

        //Assert
        server.Server.GetViewers().Select(viewer => viewer.Path).Should().Equal("cam", "7");
        answer.StatusCode.Should().Be(HttpStatusCode.Found);
        answer.Headers.Location.ToString().Should().Be("/cam");
        mounted.Headers["Location"].Should().Be("/live/cam");
    }

    [Fact]
    public async Task AnswerWatchAsync_serves_a_web_application()
    {
        //Arrange
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(TestServer.With(TestServer.User("me", "secret", StreamServerAction.Read)));
        server.Server.AddStream("cam", source.Stream);
        LiveServerRequest request = Request("GET", "/live/cam", ("Authorization", "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("me:secret"))));
        using CancellationTokenSource leaving = CancellationTokenSource.CreateLinkedTokenSource(Token);
        using MemoryStream body = new MemoryStream();

        //Act
        LiveServerReply refused = await Wait.For(server.Server.AnswerWatchAsync(Request("GET", "/live/cam"), "cam", Token));
        LiveServerReply wrongMethod = await Wait.For(server.Server.AnswerWatchAsync(Request("POST", "/live/cam"), "cam", Token));
        LiveServerReply reply = await Wait.For(server.Server.AnswerWatchAsync(request, "cam", leaving.Token));
        Task writing = reply.WriteBodyAsync(request, body, leaving.Token);
        await Wait.Until(() => server.Server.GetViewers().Any(viewer => viewer.BytesSent > 1000), "some data");
        leaving.Cancel();
        await Wait.For(writing);

        //Assert
        refused.StatusCode.Should().Be(401);
        refused.Headers["WWW-Authenticate"].Should().StartWith("Basic ");
        wrongMethod.StatusCode.Should().Be(405);
        reply.StatusCode.Should().Be(200);
        body.Length.Should().BeGreaterThan(1000);
        server.Server.ViewerCount.Should().Be(0);
    }

    private static LiveServerRequest Request(string method, string path, params (string Name, string Value)[] headers) => new LiveServerRequest(
        method,
        path,
        null,
        headers.ToDictionary(header => header.Name, header => header.Value, StringComparer.OrdinalIgnoreCase),
        default,
        new IPEndPoint(IPAddress.Loopback, 5000),
        false);
}
