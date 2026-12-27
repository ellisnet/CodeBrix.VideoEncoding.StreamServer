using System;
using System.IO;
using System.Linq;
using CodeBrix.VideoEncoding.Streaming.Core;
using CodeBrix.VideoEncoding.StreamServer.Settings;
using SilverAssertions;
using Xunit;

namespace CodeBrix.VideoEncoding.StreamServer.Tests;

public sealed class StreamServerOptionsTests
{
    [Fact]
    public void Parse_reads_a_whole_file()
    {
        //Act
        StreamServerOptions options = StreamServerOptions.Parse(
            """
            # A comment
            readTimeout: 15s
            holdViewers: 1m30s
            maxViewers: 40
            authInternalUsers:
            - user: any
              pass:
              ips: []
              permissions:
              - action: read
                path: open
            - user: admin
              pass: "12345"
              ips: ['127.0.0.1', '::1']
              permissions:
              - action: api
            authJWTRequiredClaims:
              group: [viewers, admins]
              tenant: acme
            rtspTransports: [tcp]
            rtspEncryption: "optional"
            rtspAuthMethods: [basic]
            webm: yes
            publicHost: video.example.com
            pathDefaults:
              maxReaders: 5
            paths:
              cam:
              yard/cam:
                source: rtsp://10.0.0.1:8554/yard
                sourceOnDemand: true
                sourceOnDemandStartTimeout: 500ms
                rtspTransport: udp
              "~^guest(.)$":
                publisherSetsAccess: true
              all_others:
            """);

        //Assert
        options.ReadTimeout.Should().Be(TimeSpan.FromSeconds(15));
        options.HoldViewers.Should().Be(TimeSpan.FromSeconds(90));
        options.MaxViewers.Should().Be(40);
        options.AuthInternalUsers.Select(user => user.User).Should().Equal("any", "admin");
        options.AuthInternalUsers[0].Pass.Should().BeNull();
        options.AuthInternalUsers[0].Permissions.Single().Path.Should().Be("open");
        options.AuthInternalUsers[1].Pass.Should().Be("12345");
        options.AuthInternalUsers[1].Ips.Should().Equal("127.0.0.1", "::1");
        options.AuthJwtRequiredClaims["group"].Should().Equal("viewers", "admins");
        options.AuthJwtRequiredClaims["tenant"].Should().Equal("acme");
        options.RtspTransports.Should().Be(StreamServerTransports.Tcp);
        options.RtspEncryption.Should().Be(StreamServerEncryption.Optional);
        options.RtspAuthMethods.Should().Be(RtspLoginMethods.Basic);
        options.Webm.Should().BeTrue();
        options.PublicHost.Should().Be("video.example.com");
        options.PathDefaults.MaxReaders.Should().Be(5);
        options.Paths.Keys.Should().BeEquivalentTo("cam", "yard/cam", "~^guest(.)$", "all_others");
        options.Paths["yard/cam"].SourceOnDemandStartTimeout.Should().Be(TimeSpan.FromMilliseconds(500));
        options.Paths["yard/cam"].SourceOverUdp.Should().BeTrue();
        options.Paths["~^guest(.)$"].PublisherSetsAccess.Should().BeTrue();
        options.Warnings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("rtsp: true\nrtspAdress: :8554", "rtspAdress", 2, "rtspAddress")]
    [InlineData("paths:\n  cam:\n    sorce: publisher", "paths.cam.sorce", 3, "source")]
    [InlineData("readTimeout: 10", "readTimeout", 1, "10s")]
    [InlineData("\nmaxViewers: many", "maxViewers", 2, "whole number")]
    [InlineData("protocols: [tcp]", "protocols", 1, "rtspTransports")]
    [InlineData("authMethod: ldap", "authMethod", 1, "jwt")]
    public void Parse_names_the_line_of_a_mistake(string yaml, string setting, int line, string hint)
    {
        //Act
        Action parse = () => StreamServerOptions.Parse(yaml);

        //Assert
        StreamServerSettingsException problem = parse.Should().Throw<StreamServerSettingsException>().Which;
        problem.Setting.Should().Be(setting);
        problem.Line.Should().Be(line);
        problem.Message.Should().Contain(hint);
    }

    [Theory]
    [InlineData("paths:\n  cam:\n    source: http://x/live.m3u8", "paths.cam.source", 3)]
    [InlineData("paths:\n  cam/../x:\n", "paths.cam/../x", 2)]
    [InlineData("paths:\n  '~(':\n", "paths.~(", 2)]
    [InlineData("paths:\n  all:\n    source: rtsp://x/y", "paths.all.sourceOnDemand", 3)]
    [InlineData("paths:\n  cam:\n    source: redirect", "paths.cam.sourceRedirect", 3)]
    [InlineData("rtspAddress: here", "rtspAddress", 1)]
    [InlineData("rtpAddress: :8001", "rtpAddress", 1)]
    [InlineData("rtspTransports: [udp]", "rtspTransports", 1)]
    [InlineData("authMethod: http", "authHTTPAddress", 1)]
    [InlineData("authMethod: jwt", "authJWTJWKS", 1)]
    [InlineData("rtspEncryption: strict\nrtspServerCert: missing.crt", "rtspServerCert", 2)]
    [InlineData("rtspAuthMethods: [digest]\npathDefaults:\n  publisherSetsAccess: true\npaths:\n  cam:\n", "paths.cam.publisherSetsAccess", 3)]
    [InlineData("authInternalUsers:\n- user: a\n  pass: argon2:$argon2id$v=19", "authInternalUsers[1]", 2)]
    [InlineData("authInternalUsers:\n- user: a\n  ips: [home]", "authInternalUsers[1].ips", 2)]
    [InlineData("readTimeout: 0s", "readTimeout", 1)]
    public void unusable_values_are_refused_before_the_start(string yaml, string setting, int line)
    {
        //Arrange
        StreamServerOptions options = StreamServerOptions.Parse(yaml);

        //Act
        Action create = () => new VideoStreamServer(options);

        //Assert
        StreamServerSettingsException problem = create.Should().Throw<StreamServerSettingsException>().Which;
        problem.Setting.Should().Be(setting);
        problem.Line.Should().Be(line);
    }

    [Fact]
    public void settings_of_missing_features_give_one_warning_each()
    {
        //Act
        StreamServerOptions options = StreamServerOptions.Parse(
            """
            logLevel: info
            hls: yes
            hlsAddress: :8888
            rtmp: no
            rtmpAddress: :1935
            metrics: no
            paths:
              cam:
                record: yes
                recordPath: ./x
              cam2:
                record: yes
            """);

        //Assert
        options.Warnings.Count(warning => warning.Contains("HLS")).Should().Be(1);
        options.Warnings.Count(warning => warning.Contains("Recording")).Should().Be(1);
        options.Warnings.Should().NotContain(warning => warning.Contains("RTMP"));
        options.Paths.Keys.Should().BeEquivalentTo("cam", "cam2");
    }

    [Fact]
    public void Load_finds_files_beside_the_settings()
    {
        //Arrange
        string folder = Directory.CreateTempSubdirectory("streamserver").FullName;
        using ViewingLinkSigner signer = ViewingLinkSigner.Create();
        File.WriteAllText(Path.Combine(folder, "links.pem"), signer.PublicKey);
        File.WriteAllText(Path.Combine(folder, "server.yml"), "viewingLinkPublicKeys: [links.pem]");

        try
        {
            //Act
            ServerSettings settings = ServerSettings.Create(StreamServerOptions.Load(Path.Combine(folder, "server.yml")));

            //Assert
            settings.ViewingLinkKeys.Count.Should().Be(1);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void Copy_does_not_share_anything_that_can_change()
    {
        //Arrange
        StreamServerOptions options = TestServer.With(TestServer.User("me", "x", StreamServerAction.Read));

        //Act
        StreamServerOptions copy = options.Copy();
        copy.AuthInternalUsers[0].Pass = "y";
        copy.AuthInternalUsers[0].Permissions.Clear();
        copy.Paths["all_others"].MaxReaders = 7;
        copy.PathDefaults.Fallback = "/x";
        copy.Paths["new"] = new PathOptions();

        //Assert
        copy.AuthInternalUsers[0].Id.Should().Be(options.AuthInternalUsers[0].Id);
        options.AuthInternalUsers[0].Pass.Should().Be("x");
        options.AuthInternalUsers[0].Permissions.Count.Should().Be(1);
        options.Paths["all_others"].MaxReaders.Should().BeNull();
        options.PathDefaults.Fallback.Should().BeNull();
        options.Paths.Count.Should().Be(1);
    }
}
