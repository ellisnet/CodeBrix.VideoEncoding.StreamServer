using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using SilverAssertions;
using Xunit;

namespace CodeBrix.VideoEncoding.StreamServer.Tests;

public sealed class ControlApiTests : IDisposable
{
    private readonly HttpClient web = new HttpClient();

    public void Dispose() => web.Dispose();

    [Fact]
    public async Task paths_and_sessions_are_shown_and_can_be_disconnected()
    {
        //Arrange
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(TestServer.Open());
        await server.PublishAsync(source, "yard/cam");
        TestViewer viewer = await server.WatchAsync("yard/cam?token=secret&x=1");
        await viewer.SeeAsync();

        //Act
        JsonNode list = await AskAsync(server, "GET", "v3/paths/list");
        JsonNode path = await AskAsync(server, "GET", "v3/paths/get/yard/cam");
        JsonNode sessions = await AskAsync(server, "GET", "v3/rtsp/sessions/list");
        JsonNode reading = sessions["items"].AsArray().Single(session => (string)session["state"] == "read");
        JsonNode connection = await AskAsync(server, "GET", "v3/rtspconns/get/" + reading["id"]);
        JsonNode readers = await AskAsync(server, "GET", "v3/paths/readers/list?path=yard/cam");
        JsonNode info = await AskAsync(server, "GET", "v3/info");
        JsonNode kicked = await AskAsync(server, "POST", "v3/rtspsessions/kick/" + reading["id"]);

        //Assert
        ((int)list["itemCount"]).Should().Be(1);
        ((int)list["pageCount"]).Should().Be(1);
        ((string)path["name"]).Should().Be("yard/cam");
        ((string)path["confName"]).Should().Be("all_others");
        ((bool)path["ready"]).Should().BeTrue();
        ((string)path["source"]["type"]).Should().Be("rtspSession");
        path["tracks"].AsArray().Select(track => (string)track).Should().Equal("VP8", "Opus");
        ((string)path["readers"][0]["id"]).Should().Be((string)reading["id"]);
        ((int)sessions["itemCount"]).Should().Be(2);
        ((string)reading["query"]).Should().Be("token=...&x=1");
        ((string)connection["session"]).Should().Be((string)reading["id"]);
        ((int)readers["itemCount"]).Should().Be(1);
        ((string)info["version"]).Should().NotBeNullOrEmpty();
        ((string)kicked["status"]).Should().Be("ok");
        await Wait.For(viewer.Watching);
    }

    [Fact]
    public async Task paths_can_be_added_changed_and_deleted()
    {
        //Arrange
        StreamServerOptions options = TestServer.Open();
        options.Paths.Clear();
        options.PathDefaults.MaxReaders = 9;
        await using TestSource source = new TestSource();
        await using TestServer server = await TestServer.StartAsync(options);

        //Act
        await AskAsync(server, "POST", "v3/config/paths/add/yard/cam", "{\"maxReaders\":3}");
        JsonNode twice = await AskAsync(server, "POST", "v3/config/paths/add/yard/cam", "{}", HttpStatusCode.BadRequest);
        await server.PublishAsync(source, "yard/cam");
        TestViewer viewer = await server.WatchAsync("yard/cam");
        await viewer.SeeAsync();
        await AskAsync(server, "PATCH", "v3/config/paths/patch/yard/cam", "{\"fallback\":\"/other\"}");
        JsonNode patched = await AskAsync(server, "GET", "v3/config/paths/get/yard/cam");
        await viewer.SeeAsync();
        JsonNode wrong = await AskAsync(server, "PATCH", "v3/config/paths/patch/yard/cam", "{\"maxReaders\":\"x\"}", HttpStatusCode.BadRequest);
        await AskAsync(server, "POST", "v3/config/paths/replace/yard/cam", "{\"overridePublisher\":false}");
        JsonNode replaced = await AskAsync(server, "GET", "v3/config/paths/get/yard/cam");
        await AskAsync(server, "DELETE", "v3/config/paths/delete/yard/cam");
        JsonNode gone = await AskAsync(server, "GET", "v3/config/paths/get/yard/cam", null, HttpStatusCode.NotFound);

        //Assert
        ((string)twice["status"]).Should().Be("error");
        ((int)patched["maxReaders"]).Should().Be(3);
        ((string)patched["fallback"]).Should().Be("/other");
        ((string)patched["source"]).Should().Be("publisher");
        ((string)patched["sourceOnDemandCloseAfter"]).Should().Be("10s");
        ((string)wrong["error"]).Should().Contain("maxReaders");
        ((int)replaced["maxReaders"]).Should().Be(9, "the default is back");
        ((bool)replaced["overridePublisher"]).Should().BeFalse();
        ((string)gone["error"]).Should().NotBeNullOrEmpty();
        await Wait.For(viewer.Watching);
    }

    [Fact]
    public async Task users_can_be_changed_and_their_passwords_stay_hidden()
    {
        //Arrange
        await using TestServer server = await TestServer.StartAsync(TestServer.With(
            TestServer.User("admin", "a-secret", StreamServerAction.Api), TestServer.User("guest", "g-secret", StreamServerAction.Read)));
        web.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("admin:a-secret")));

        //Act
        JsonNode list = await AskAsync(server, "GET", "v3/config/internal-users/list");
        JsonNode global = await AskAsync(server, "GET", "v3/config/global/get");
        JsonNode added = await AskAsync(server, "POST", "v3/config/internal-users/add", "{\"user\":\"new\",\"pass\":\"n\",\"permissions\":[{\"action\":\"read\",\"path\":\"cam\"}]}");
        string id = (string)added["id"];
        await AskAsync(server, "PATCH", "v3/config/internal-users/patch/" + id, "{\"user\":\"newer\"}");
        JsonNode changed = await AskAsync(server, "GET", "v3/config/internal-users/get/" + id);
        await AskAsync(server, "PATCH", "v3/config/internal-users/patch/" + id, "{\"pass\":\"********\"}", HttpStatusCode.BadRequest);
        string password = server.Server.Settings.Options.AuthInternalUsers[2].Pass;
        await AskAsync(server, "DELETE", "v3/config/internal-users/delete/" + id);

        //Assert
        ((int)list["itemCount"]).Should().Be(2);
        (list.ToJsonString() + global.ToJsonString()).Should().NotContain("secret");
        ((string)changed["user"]).Should().Be("newer");
        ((string)changed["permissions"][0]["path"]).Should().Be("cam");
        password.Should().Be("n");
        server.Server.Settings.Options.AuthInternalUsers.Count.Should().Be(2);
    }

    [Fact]
    public async Task global_settings_can_be_changed_even_the_port_of_the_api()
    {
        //Arrange
        await using TestServer server = await TestServer.StartAsync(TestServer.Open());
        IPEndPoint old = server.Server.ApiEndPoint;

        //Act
        await AskAsync(server, "PATCH", "v3/config/global/patch", "{\"maxViewers\":7,\"holdViewers\":\"3s\"}");
        JsonNode global = await AskAsync(server, "GET", "v3/config/global/get");
        JsonNode unknown = await AskAsync(server, "PATCH", "v3/config/global/patch", "{\"maxViewer\":7}", HttpStatusCode.BadRequest);
        JsonNode moved = await AskAsync(server, "PATCH", "v3/config/global/patch", "{\"apiAddress\":\"nowhere\"}", HttpStatusCode.BadRequest);
        JsonNode reallyMoved = await AskAsync(server, "PATCH", "v3/config/global/patch", "{\"apiAddress\":\"[::1]:0\"}");
        await Wait.Until(() => server.Server.ApiEndPoint != null && !server.Server.ApiEndPoint.Equals(old), "the new port");
        JsonNode there = await AskAsync(server, "GET", "v3/info");

        //Assert
        ((int)global["maxViewers"]).Should().Be(7);
        ((string)global["holdViewers"]).Should().Be("3s");
        ((string)unknown["error"]).Should().Contain("maxViewers");
        ((string)moved["status"]).Should().Be("error");
        ((string)reallyMoved["status"]).Should().Be("ok");
        there["version"].Should().NotBeNull();
    }

    [Fact]
    public async Task the_api_is_closed_to_others()
    {
        //Arrange
        await using TestServer server = await TestServer.StartAsync(TestServer.With(TestServer.Anybody(StreamServerAction.Read, StreamServerAction.Metrics)));

        //Act
        using HttpResponseMessage api = await SendAsync(server, "GET", "v3/paths/list");
        using HttpResponseMessage nonsense = await SendAsync(server, "GET", "nonsense");
        JsonNode status = await AskAsync(server, "GET", "v3/codebrix/status?path=cam");

        //Assert
        api.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        nonsense.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "it must not tell what exists");
        ((bool)status["running"]).Should().BeTrue();
        ((bool)status["path"]["configured"]).Should().BeTrue();
        ((bool)status["path"]["available"]).Should().BeFalse();
    }

    [Fact]
    public async Task lists_come_in_pages()
    {
        //Arrange
        StreamServerOptions options = TestServer.Open();
        for (int i = 0; i < 5; i++) options.Paths["p" + i] = new PathOptions();
        await using TestServer server = await TestServer.StartAsync(options);

        //Act
        JsonNode page = await AskAsync(server, "GET", "v3/paths/list?itemsPerPage=2&page=2");
        await AskAsync(server, "GET", "v3/paths/list?itemsPerPage=0", null, HttpStatusCode.BadRequest);
        await AskAsync(server, "GET", "v3/paths/list?page=x", null, HttpStatusCode.BadRequest);
        await AskAsync(server, "POST", "v3/paths/list", "{}", HttpStatusCode.MethodNotAllowed);

        //Assert
        ((int)page["itemCount"]).Should().Be(5);
        ((int)page["pageCount"]).Should().Be(3);
        page["items"].AsArray().Select(item => (string)item["name"]).Should().Equal("p4");
    }

    private async Task<HttpResponseMessage> SendAsync(TestServer server, string method, string path, string body = null)
    {
        using HttpRequestMessage request = new HttpRequestMessage(new HttpMethod(method), server.Api + path);
        if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return await Wait.For(web.SendAsync(request, TestContext.Current.CancellationToken));
    }

    private async Task<JsonNode> AskAsync(TestServer server, string method, string path, string body = null, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using HttpResponseMessage response = await SendAsync(server, method, path, body);
        string text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(expected, "{0} {1} said {2}", method, path, text);
        return JsonNode.Parse(text);
    }
}
