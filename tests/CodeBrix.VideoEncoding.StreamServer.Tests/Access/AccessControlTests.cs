using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.Streaming.Core;
using CodeBrix.VideoEncoding.StreamServer.Access;
using CodeBrix.VideoEncoding.StreamServer.Settings;
using SilverAssertions;
using Xunit;

namespace CodeBrix.VideoEncoding.StreamServer.Tests.Access;

public sealed class AccessControlTests
{
    private readonly ConcurrentQueue<string> reports = new ConcurrentQueue<string>();
    private readonly StreamServerOptions options = new StreamServerOptions();
    private readonly TokenIssuer issuer = new TokenIssuer();

    [Theory]
    [InlineData("me", "secret", "cam", true)]
    [InlineData("me", "Secret", "cam", false)]
    [InlineData("me", "", "cam", false)]
    [InlineData("Me", "secret", "cam", false)]
    [InlineData("me", "secret", "camera", false)]
    [InlineData("me", "secret", "yard/1", true)]
    [InlineData("me", "secret", "yard/12", false)]
    [InlineData("", "", "free", true)]
    [InlineData("whoever", "x", "free", true)]
    [InlineData("", "", "cam", false)]
    public async Task users_are_checked(string user, string password, string path, bool isAllowed)
    {
        //Arrange
        StreamServerUser me = TestServer.User("me", "secret");
        me.Permissions.Add(new StreamPermission(StreamServerAction.Read, "cam"));
        me.Permissions.Add(new StreamPermission(StreamServerAction.Read, "~^yard/[0-9]$"));
        StreamServerUser anybody = TestServer.User("any", null);
        anybody.Permissions.Add(new StreamPermission(StreamServerAction.Read, "free"));
        options.AuthInternalUsers.Add(me);
        options.AuthInternalUsers.Add(anybody);

        //Act
        AccessAnswer answer = await CheckAsync(Question(path, user.Length == 0 ? null : Basic(user, password)));

        //Assert
        answer.IsAllowed.Should().Be(isAllowed);
    }

    [Theory]
    [InlineData("192.0.2.7", true)]
    [InlineData("::ffff:192.0.2.7", true)]
    [InlineData("192.0.3.7", false)]
    [InlineData("2001:db8::5", true)]
    [InlineData("2001:db9::5", false)]
    public async Task addresses_are_checked(string address, bool isAllowed)
    {
        //Arrange
        StreamServerUser user = TestServer.Anybody(StreamServerAction.Read);
        user.Ips.Add("192.0.2.0/24");
        user.Ips.Add("2001:db8::/32");
        options.AuthInternalUsers.Add(user);

        //Act
        AccessAnswer answer = await CheckAsync(Question("cam", address: address));

        //Assert
        answer.IsAllowed.Should().Be(isAllowed);
    }

    [Fact]
    public async Task hashed_names_and_passwords_work()
    {
        //Arrange
        options.AuthInternalUsers.Add(TestServer.User(StreamServerUser.HashPassword("me"), StreamServerUser.HashPassword("secret"), StreamServerAction.Read));

        //Act
        AccessAnswer right = await CheckAsync(Question("cam", Basic("me", "secret")));
        AccessAnswer wrong = await CheckAsync(Question("cam", Basic("me", "secret2")));
        AccessAnswer theHash = await CheckAsync(Question("cam", Basic("me", StreamServerUser.HashPassword("secret"))));

        //Assert
        right.IsAllowed.Should().BeTrue();
        wrong.IsAllowed.Should().BeFalse();
        theHash.IsAllowed.Should().BeFalse();
    }

    [Fact]
    public async Task a_token_allows_what_its_claim_says()
    {
        //Arrange
        UseTokens();
        string token = issuer.Token(TokenIssuer.Allow("read", "~^cam"));

        //Act
        AccessAnswer header = await CheckAsync(Question("cam1", "Bearer " + token));
        AccessAnswer query = await CheckAsync(Question("cam1", query: "token=" + token));
        AccessAnswer otherQuery = await CheckAsync(Question("cam1", query: "x=1&jwt=" + token));
        AccessAnswer password = await CheckAsync(Question("cam1", Basic("whoever", token)));
        AccessAnswer otherPath = await CheckAsync(Question("yard", "Bearer " + token));
        AccessAnswer otherAction = await CheckAsync(Question("cam1", "Bearer " + token, action: StreamServerAction.Publish));

        //Assert
        header.IsAllowed.Should().BeTrue();
        header.UserName.Should().Be("me");
        header.ExpiresAt.Should().BeCloseTo(DateTimeOffset.UtcNow.AddHours(1), TimeSpan.FromSeconds(10));
        query.IsAllowed.Should().BeTrue();
        otherQuery.IsAllowed.Should().BeTrue();
        password.IsAllowed.Should().BeTrue();
        otherPath.IsAllowed.Should().BeFalse();
        otherAction.IsAllowed.Should().BeFalse();
    }

    [Fact]
    public async Task bad_tokens_are_refused_with_a_reason()
    {
        //Arrange
        UseTokens();
        options.AuthJwtAudience = "video";
        options.AuthJwtIssuer = issuer.Issuer;
        Dictionary<string, object> claims = TokenIssuer.Allow("read");
        string good = issuer.Token(claims);
        TokenIssuer other = new TokenIssuer();
        string[] bad =
        [
            issuer.Token(claims, TimeSpan.FromMinutes(-5)),
            issuer.Token(claims, audience: "shop"),
            issuer.TokenSignedWithPublicKey(claims),
            issuer.UnsignedToken(claims),
            other.Token(claims),
            good.Substring(0, good.Length - 6) + "AAAAAA",
            "ey.not.atoken",
            new TokenIssuer { Issuer = "https://evil.example" }.Token(claims)
        ];

        //Act
        AccessAnswer accepted = await CheckAsync(Question("cam", "Bearer " + good));
        List<bool> answers = new List<bool>();
        foreach (string token in bad) answers.Add((await CheckAsync(Question("cam", "Bearer " + token))).IsAllowed);

        //Assert
        accepted.IsAllowed.Should().BeTrue();
        answers.Should().AllBeEquivalentTo(false);
        reports.Count.Should().Be(bad.Length);
        string all = string.Join('\n', reports);
        all.Should().Contain("it has expired").And.Contain("it is meant for another audience");
        foreach (string token in bad) all.Should().NotContain(token);
    }

    [Fact]
    public async Task required_claims_and_default_permissions_work_with_ordinary_providers()
    {
        //Arrange
        UseTokens();
        options.AuthJwtRequiredClaims["realm_access.roles"] = ["viewer", "admin"];
        options.AuthJwtRequiredClaims["scope"] = ["video"];
        options.AuthJwtDefaultPermissions.Add(new StreamPermission(StreamServerAction.Read));
        string Token(string role, string scope) => issuer.Token(new Dictionary<string, object>
        {
            ["realm_access"] = new Dictionary<string, object> { ["roles"] = new[] { "x", role } }, ["scope"] = scope
        });

        //Act
        AccessAnswer right = await CheckAsync(Question("cam", "Bearer " + Token("viewer", "openid video")));
        AccessAnswer wrongRole = await CheckAsync(Question("cam", "Bearer " + Token("cleaner", "openid video")));
        AccessAnswer wrongScope = await CheckAsync(Question("cam", "Bearer " + Token("viewer", "openid videos")));

        //Assert
        right.IsAllowed.Should().BeTrue();
        wrongRole.IsAllowed.Should().BeFalse();
        wrongScope.IsAllowed.Should().BeFalse();
    }

    [Fact]
    public async Task keys_come_from_an_openid_provider_and_are_renewed()
    {
        //Arrange
        await using TestWebServer provider = new TestWebServer();
        string keys = issuer.KeySet();
        issuer.Issuer = provider.Address;
        provider.Answer = (path, _) => path switch
        {
            "/.well-known/openid-configuration" => (200, issuer.Description(provider.Address + "/keys")),
            "/keys" => (200, keys),
            _ => (404, "{}")
        };
        options.AuthMethod = StreamServerAuthMethod.Jwt;
        options.AuthJwtOpenIdConfiguration = provider.Address;
        using AccessControl access = Create();
        string first = issuer.Token(TokenIssuer.Allow("read"));

        //Act
        AccessAnswer withFirst = await access.CheckAsync(Question("cam", "Bearer " + first), null, TestContext.Current.CancellationToken);
        issuer.ChangeKey();
        keys = issuer.KeySet();
        string second = issuer.Token(TokenIssuer.Allow("read"));
        AccessAnswer tooEarly = await access.CheckAsync(Question("cam", "Bearer " + second), null, TestContext.Current.CancellationToken);
        access.RefreshKeys();
        AccessAnswer withSecond = await access.CheckAsync(Question("cam", "Bearer " + second), null, TestContext.Current.CancellationToken);
        issuer.Issuer = "https://evil.example";
        AccessAnswer otherIssuer = await access.CheckAsync(Question("cam", "Bearer " + issuer.Token(TokenIssuer.Allow("read"))), null, TestContext.Current.CancellationToken);

        //Assert
        withFirst.IsAllowed.Should().BeTrue();
        tooEarly.IsAllowed.Should().BeFalse("unknown keys must not make the server ask again and again");
        withSecond.IsAllowed.Should().BeTrue();
        otherIssuer.IsAllowed.Should().BeFalse();
        provider.Paths.Should().Equal("/.well-known/openid-configuration", "/keys", "/.well-known/openid-configuration", "/keys");
    }

    [Fact]
    public async Task a_login_service_is_asked()
    {
        //Arrange
        await using TestWebServer service = new TestWebServer();
        ConcurrentQueue<string> bodies = new ConcurrentQueue<string>();
        service.Answer = (_, body) =>
        {
            bodies.Enqueue(body);
            return body.Contains("\"password\":\"yes\"") ? (200, "{\"expireAt\":\"2100-01-01T00:00:00Z\"}") : body.Contains("\"password\":\"late\"") ? (200, "{\"expireAt\":\"2000-01-01T00:00:00Z\"}") : (401, string.Empty);
        };
        options.AuthMethod = StreamServerAuthMethod.Http;
        options.AuthHttpAddress = service.Address + "/check";
        options.AuthHttpExclude.Add(new StreamPermission(StreamServerAction.Read, "free"));

        //Act
        AccessAnswer right = await CheckAsync(Question("cam", Basic("me", "yes"), "a=b", address: "::ffff:192.0.2.1"));
        AccessAnswer wrong = await CheckAsync(Question("cam", Basic("me", "no")));
        AccessAnswer late = await CheckAsync(Question("cam", Basic("me", "late")));
        AccessAnswer free = await CheckAsync(Question("free"));

        //Assert
        right.IsAllowed.Should().BeTrue();
        right.ExpiresAt.Value.Year.Should().Be(2100);
        wrong.IsAllowed.Should().BeFalse();
        late.IsAllowed.Should().BeFalse();
        free.IsAllowed.Should().BeTrue();
        bodies.Count.Should().Be(3);
        bodies.TryPeek(out string body);
        body.Should().Be("{\"ip\":\"192.0.2.1\",\"user\":\"me\",\"password\":\"yes\",\"token\":\"\",\"action\":\"read\",\"path\":\"cam\",\"protocol\":\"rtsp\",\"id\":null,\"query\":\"a=b\",\"userAgent\":\"test\"}");
    }

    [Fact]
    public async Task nobody_comes_in_when_the_login_service_is_away()
    {
        //Arrange
        TestWebServer service = new TestWebServer();
        options.AuthMethod = StreamServerAuthMethod.Http;
        options.AuthHttpAddress = service.Address;
        await service.DisposeAsync();

        //Act
        AccessAnswer answer = await CheckAsync(Question("cam", Basic("me", "yes")));

        //Assert
        answer.IsAllowed.Should().BeFalse();
        reports.Should().ContainSingle().Which.Should().StartWith("The login service could not be asked:");
    }

    [Fact]
    public async Task viewing_links_open_one_path_for_watching_only()
    {
        //Arrange
        UseTokens();
        using ViewingLinkSigner signer = ViewingLinkSigner.Create();
        using ViewingLinkSigner stranger = ViewingLinkSigner.Create();
        options.ViewingLinkPublicKeys.Add(signer.PublicKey);

        // The key would be right for ordinary tokens too; a link must not become one.
        options.AuthJwtPublicKeys.Add(signer.PublicKey);
        options.AuthJwtDefaultPermissions.Add(new StreamPermission(StreamServerAction.Publish));
        options.AuthJwtDefaultPermissions.Add(new StreamPermission(StreamServerAction.Api));
        string link = signer.CreateToken("/yard/cam", TimeSpan.FromMinutes(5), "guest");

        //Act
        AccessAnswer right = await CheckAsync(Question("yard/cam", query: "token=" + link));
        AccessAnswer otherPath = await CheckAsync(Question("yard/cam2", query: "token=" + link));
        AccessAnswer publish = await CheckAsync(Question("yard/cam", query: "token=" + link, action: StreamServerAction.Publish));
        AccessAnswer api = await CheckAsync(Question(string.Empty, query: "token=" + link, action: StreamServerAction.Api));
        AccessAnswer foreign = await CheckAsync(Question("yard/cam", query: "token=" + stranger.CreateToken("yard/cam", TimeSpan.FromMinutes(5))));

        //Assert
        right.IsAllowed.Should().BeTrue();
        right.UserName.Should().Be("guest");
        otherPath.IsAllowed.Should().BeFalse();
        publish.IsAllowed.Should().BeFalse();
        api.IsAllowed.Should().BeFalse();
        foreign.IsAllowed.Should().BeFalse();
    }

    [Fact]
    public async Task tokens_in_web_addresses_can_be_switched_off()
    {
        //Arrange
        UseTokens();
        string token = issuer.Token(TokenIssuer.Allow("read"));

        //Act
        AccessAnswer answer = await CheckAsync(new AccessQuestion(StreamServerAction.Read, "cam", Request(null, "token=" + token), IPAddress.Loopback, "webm", allowTokenInQuery: false));

        //Assert
        answer.IsAllowed.Should().BeFalse();
    }

    private static string Basic(string user, string password) => "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(user + ":" + password));

    private static AccessQuestion Question(string path, string authorization = null, string query = null, StreamServerAction action = StreamServerAction.Read, string address = "127.0.0.1") =>
        new AccessQuestion(action, path, Request(authorization, query), IPAddress.Parse(address), "rtsp", allowTokenInQuery: true);

    private static LiveServerRequest Request(string authorization, string query)
    {
        Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["User-Agent"] = "test" };
        if (authorization != null) headers["Authorization"] = authorization;
        return new LiveServerRequest("GET", "/x", query, headers, default, new IPEndPoint(IPAddress.Loopback, 5000), false);
    }

    private void UseTokens()
    {
        options.AuthMethod = StreamServerAuthMethod.Jwt;
        options.AuthJwtPublicKeys.Add(issuer.PublicKeyPem);
    }

    private AccessControl Create() => new AccessControl(ServerSettings.Create(options), reports.Enqueue);

    private async Task<AccessAnswer> CheckAsync(AccessQuestion question)
    {
        using AccessControl access = Create();
        return await access.CheckAsync(question, null, TestContext.Current.CancellationToken);
    }
}
