================================================================================
AGENT-README: CodeBrix.VideoEncoding.StreamServer
A Guide for AI Coding Agents - CONSUMING the CodeBrix.VideoEncoding.StreamServer.MitLicenseForever NuGet package
================================================================================

OVERVIEW
========
CodeBrix.VideoEncoding.StreamServer takes a live stream in ONCE and passes it on
to many viewers, without encoding it again: VP8 video and Opus sound.

    camera app --RTSP(S)--> VideoStreamServer --+--> http(s)://  VLC, web pages
    other server <--fetch-- (paths, logins,     +--> rtsp(s)://  VLC, players,
    your own LiveStream --> limits, events)     |               replicas
                                                +--> control API (JSON)

Three ways to use it:
    1. INSIDE AN ASP.NET CORE APPLICATION (the usual way for a server in the
       internet). The application answers HTTP and HTTPS and passes requests on;
       this library listens for RTSP on ports of its own.
    2. In any other .NET application; the library can open HTTP ports too.
    3. For the application's own streams (AddStream), with or without publishers.

It is a library, fully managed, on plain sockets. It does not reference ASP.NET
Core. NOBODY MAY DO ANYTHING until users or another login method are set up, and
only paths that the settings name or match exist.

Provenance: names, defaults and logic of paths, permissions, settings file and
control API follow MediaMTX (MIT, see THIRD-PARTY-NOTICES.txt), so its
documentation helps with those; the code is new. "ADDITION" below marks what
goes beyond it.

Target framework: .NET 10 or later.

INSTALLATION
============
    dotnet add package CodeBrix.VideoEncoding.StreamServer.MitLicenseForever

PackageId:  CodeBrix.VideoEncoding.StreamServer.MitLicenseForever
Assembly:   CodeBrix.VideoEncoding.StreamServer
License:    MIT

Dependencies (arrive automatically):
    CodeBrix.VideoEncoding.Streaming.Core.MitLicenseForever   streams, protocols,
        RtspPublisher, ViewerAccess, LiveServerRequest, LiveServerReply,
        ServerCertificate; read its AGENT-README too when you publish or make
        streams yourself
    CodeBrix.YamlParse.MitLicenseForever
    Microsoft.IdentityModel.Protocols.OpenIdConnect

KEY NAMESPACES / USINGS
=======================
    using CodeBrix.VideoEncoding.StreamServer;       // everything in this package
    using CodeBrix.VideoEncoding.Streaming.Core;     // LiveStream, ViewerAccess,
                                                     // LiveServerRequest/-Reply,
                                                     // ServerCertificate
    using System.Net;                                // IPEndPoint

CORE API REFERENCE
==================

VideoStreamServer : IAsyncDisposable
------------------------------------
    VideoStreamServer(StreamServerOptions options)
        Checks and copies the settings. StreamServerSettingsException.
    Task StartAsync(CancellationToken = default)
        Opens the ports. IOException when one is in use; the message names it.
    Task StopAsync()                      for good; a stopped server cannot start
                                          again - create another one
    Task ReloadAsync(StreamServerOptions options, CancellationToken = default)
        ALL settings, not only the changed ones. Throws and keeps the old ones
        when something is wrong. Disturbs only whom the change concerns.

    Task<LiveServerReply> AnswerWatchAsync(LiveServerRequest request,
                                           string path, CancellationToken)
    Task<LiveServerReply> AnswerApiAsync(LiveServerRequest request,
                                         string path, CancellationToken)
        For applications with a web server of their own; see ASP.NET CORE.

    void AddStream(string path, LiveStream stream, ViewerAccess viewerAccess = null)
        Offers a stream of the application. The path must be in the settings with
        the source "publisher". viewerAccess lets others in besides the users of
        the settings. The stream stays yours.
    bool RemoveStream(string path)
    IReadOnlyList<string> GetViewerAddresses(string path, string host,
                                             string userName = null)
        The addresses, best first; the password is written as {password}.

    IReadOnlyList<StreamServerPath> GetPaths()
    IReadOnlyList<StreamServerViewer> GetViewers()
    bool DisconnectViewer(Guid id)        a player may come back if it still may
    bool DisconnectPublisher(string path)
    bool IsRunning; DateTimeOffset? StartedAt; int ViewerCount
    IPEndPoint RtspEndPoint, RtspsEndPoint, WebmEndPoint, ApiEndPoint   or null

    Events, one after the other on a thread of their own:
    StreamAvailable, StreamUnavailable    e.Path  (StreamServerPath)
    ViewerJoined, ViewerLeft              e.Viewer (StreamServerViewer)
    StreamNoLongerNeeded                  e.Path; see STREAMS ON REQUEST
    Message                               e.Level (Information, Warning, Error),
                                          e.Text; send it to your log
    Raised on the thread of the request - return quickly:
    StreamRequested                       see STREAMS ON REQUEST

StreamServerPath: Name, SettingsName, IsAvailable, AvailableSince, SourceKind
    (Publisher, SecurePublisher, Fetched, Application; null = none), SourceId,
    PublisherName, SourceEndPoint, LastError, ViewerCount, Width, Height,
    HasAudio, BytesReceived, PacketsLost, BytesSent
StreamServerViewer: Id, Path, Protocol ("rtsp", "rtsps", "http", "https"),
    UserName, RemoteEndPoint, UserAgent, ConnectedAt, ExpiresAt, BytesSent,
    SkipCount
    Both are snapshots; ask again for new values.

StreamServerOptions
-------------------
    static StreamServerOptions Load(string path)    a YAML file
    static StreamServerOptions Parse(string yaml)
        StreamServerSettingsException { Setting, Problem, Line } for anything
        unknown or unusable. File names in the file are relative to its folder.
    IReadOnlyList<string> Warnings       settings of features that are not
                                         available here; also sent as Message

    C# property (type)            setting name           default
    RtspAddress                   rtspAddress            :8554
    RtspsAddress                  rtspsAddress           :8322
    RtpAddress, RtcpAddress       rtpAddress, ...        :8000, :8001 (UDP)
    Rtsp (bool)                   rtsp                   true
    RtspTransports                rtspTransports         [udp, tcp]
    RtspEncryption                rtspEncryption         "no", strict, optional
    RtspServerKey, RtspServerCert rtspServerKey, ...     server.key, server.crt
    RtspCertificate               (C# only)              ServerCertificate
    RtspAuthMethods               rtspAuthMethods        [basic]; digest needs
                                                         readable passwords
    Webm (bool), WebmAddress      webm, webmAddress      false, :8080   ADDITION
        The library's own HTTP port for viewers. WebmEncryption, WebmServerKey,
        WebmServerCert, WebmCertificate, WebmTrustedProxies likewise.
    Api (bool), ApiAddress        api, apiAddress        false, :9997
        ApiEncryption, ApiServerKey, ApiServerCert, ApiCertificate,
        ApiTrustedProxies likewise.
    MaxViewers (int)              maxViewers             0 = no limit   ADDITION
    HoldViewers (TimeSpan)        holdViewers            20s            ADDITION
        How long viewers stay when a stream breaks off, to go on by themselves.
    ReadTimeout, WriteTimeout     readTimeout, ...       10s
    UdpMaxPayloadSize             udpMaxPayloadSize      1200
    PublicHost (string)           publicHost             null           ADDITION
    PublicHttpAddress (string)    publicHTTPAddress      null           ADDITION
        https://video.example.com/live/{path} - how viewers reach the web
        application. {host} = PublicHost, or the name the publisher used.
    StreamOptions                 (C# only)              LiveStreamOptions with
        how viewers are treated: MaxViewerBacklog, MinKeyFrameRequestInterval,
        InterleaveDelay
    PathDefaults (PathOptions)    pathDefaults
    Paths (IDictionary<string, PathOptions>)   paths     EMPTY = nothing exists

    An address is ":8554" (everywhere) or "127.0.0.1:8554" (only there). Times
    in a file have units: 500ms, 10s, 2m30s, 1d. Port 0 picks a free port.

PathOptions   (null = from PathDefaults, then the default here)
-----------
    Source                      source                      publisher
        "publisher"             somebody sends it in, or AddStream
        "rtsp://user:pass@h/p"  this server fetches it (also rtsps://)
        "redirect"              viewers are sent to SourceRedirect
    SourceFingerprint           sourceFingerprint           SHA-256 of a self-made
                                                            certificate
    SourceOnDemand              sourceOnDemand              false; must be true
                                                            for a group of paths
    SourceOnDemandStartTimeout, SourceOnDemandCloseAfter    10s, 10s
    SourceOverUdp               rtspTransport: udp          TCP
    MaxReaders                  maxReaders                  0 = no limit
    OverridePublisher           overridePublisher           true
    SourceRedirect, Fallback    sourceRedirect, fallback    "/other" or a
                                                            complete address
    PublisherSetsAccess         publisherSetsAccess         false       ADDITION

    Keys of Paths:   "cam", "floor1/cam"    one path
                     "~^cam(.+)$"           a regular expression; $G1, $G2 ... in
                                            Source, SourceRedirect and Fallback
                                            stand for its groups
                     "all_others"           every other valid name
    Names: letters, digits, _ - . and / between parts. First the exact name, then
    expressions in the order of their text, then all_others.

LOGINS
------
AuthMethod (authMethod) chooses who checks. Viewing links work beside each.

1. Internal (default): AuthInternalUsers (authInternalUsers)
    StreamServerUser { User, Pass, Ips, Permissions }
        User "any" is everybody. Pass null needs none. Ips: addresses and
        networks ("192.0.2.0/24"); empty = everywhere. User and Pass can be
        hashes: StreamServerUser.HashPassword("...") gives "sha256:...".
    StreamPermission(StreamServerAction action, string path = null)
        Publish, Read, Api, Metrics (status for StreamServerPicker) and others
        without a function here. Path: null = all, "cam", "~^floor1/".
2. Jwt: AuthJwtJwks (a key set's address), AuthJwtOpenIdConfiguration (a
    provider's address; ADDITION) or AuthJwtPublicKeys (PEM text or files;
    ADDITION). Then
    AuthJwtClaimKey "mediamtx_permissions": [{"action":"read","path":"cam"}]
    AuthJwtIssuer, AuthJwtAudience       set the audience whenever the provider
                                         serves other applications too
    AuthJwtRequiredClaims                ADDITION: "realm_access.roles" ->
                                         ["viewer"]; one value of each is needed
    AuthJwtDefaultPermissions            ADDITION: for tokens without the claim,
                                         which most providers cannot issue
    AuthJwtExclude, AuthJwtInHttpQuery (true)
    A viewer hands over a token as "Authorization: Bearer ...", as the PASSWORD
    of any user name, or in the address: ?token=...  Signatures RS, PS and ES
    are accepted, shared secrets never.
3. Http: AuthHttpAddress gets a POST with JSON (ip, user, password, token,
    action, path, protocol, id, query, userAgent) for everybody who comes;
    200 to 299 = yes. AuthHttpExclude, AuthHttpFingerprint.
4. Application: AccessCheck decides alone (C# only). With the other methods it
    is asked after they have said yes, and can still say no:
        options.AccessCheck = async (access, cancel) =>
            await db.MayWatchAsync(access.UserName, access.Path, cancel);
    StreamServerAccess { Action, Path, UserName, Token, IsAuthenticated, Request
    (LiveServerRequest with Password and headers), GetClaims(name) }

AuthDisconnectOnExpiry (ADDITION, false): a token's end limits starting to watch;
true disconnects those who are watching as well.
A wrong login is answered after a random wait of up to 4 seconds.

VIEWING LINKS (ADDITION)
------------------------
    using ViewingLinkSigner signer = ViewingLinkSigner.Create();   once; keep
    File.WriteAllText("links.key", signer.ExportPrivateKey());     this secret
    options.ViewingLinkPublicKeys.Add(signer.PublicKey);           on servers
    string link = signer.CreateLink("https://host/live/{path}", "cam",
                                    TimeSpan.FromHours(2), "customer 17");
A link opens one path, for watching only, until it expires. ViewingLinkSigner:
Create(), FromPrivateKey(pem), FromPrivateKeyFile(path), ExportPrivateKey(),
PublicKey, CreateToken(path, validFor, viewer = null), CreateLink(address, path,
validFor, viewer = null). It also works with rtsp:// addresses.

PUBLISHER SETS ACCESS (ADDITION)
--------------------------------
With PublisherSetsAccess = true, an RtspPublisher can send ViewerAccess.Anonymous
or ViewerAccess.Login(user, password) along, and afterwards finds the complete
addresses in ViewerAddresses, for example
    https://friends:{password}@video.example.com/live/aquariumcam2
Nothing has to be looked up on the server. The publisher itself needs a login
with the permission Publish.
  - It holds for that path as long as it publishes. Rules for everybody ("any")
    do not count on such a path; users with a login of their own keep theirs.
  - Nobody else can take the name over meanwhile, only the same user.
  - RtspPublisher refuses to send a viewers' password over rtsp:// unless
    AllowUnencryptedViewerPassword is set. Use rtsps://.
  - Unencrypted addresses are left out when there are encrypted ones.
  - Without PublisherSetsAccess such a publisher gets 403.

ASP.NET CORE
------------
Copy StreamServerEndpoints.cs from the sample; this is its core:

    app.MapGet("/live/{**path}", async (HttpContext http, string path) =>
    {
        Dictionary<string, string> headers = http.Request.Headers.ToDictionary(
            h => h.Key, h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        LiveServerRequest request = new LiveServerRequest(
            http.Request.Method, http.Request.Path.Value,
            http.Request.QueryString.Value, headers, default,
            new IPEndPoint(http.Connection.RemoteIpAddress, http.Connection.RemotePort),
            http.Request.IsHttps);
        LiveServerReply reply = await server.AnswerWatchAsync(request, path, http.RequestAborted);
        http.Response.StatusCode = reply.StatusCode;
        foreach (var header in reply.Headers) http.Response.Headers[header.Key] = header.Value;
        await reply.WriteBodyAsync(request, http.Response.Body, http.RequestAborted);
    });

  - ALWAYS call WriteBodyAsync: it sends the stream, and gives the viewer's place
    back. For a stream it runs until the viewer leaves.
  - Register the server as a singleton; StartAsync and StopAsync belong in a
    hosted service.
  - Cancel with IHostApplicationLifetime.ApplicationStopping too, or stopping the
    application waits for viewers.
  - Behind a reverse proxy use ForwardedHeadersMiddleware, so that
    RemoteIpAddress is the viewer's. The proxy must not buffer.
  - RTSP does not go through a web proxy; open its ports in the firewall.
  - AnswerApiAsync takes the path from "v3/" on, and the request's body.
  - In a web page:  <video src="/live/cam" autoplay muted playsinline></video>
    Browsers that play VP8 WebM show it; there is no HLS.

STREAMS ON REQUEST
------------------
    server.StreamRequested += (_, e) =>
    {
        if (e.Path != "garden") return;              // then the viewer gets 404
        e.WaitFor = TimeSpan.FromSeconds(10);        // the viewer waits so long
        _ = StartCameraAsync();                      // ... AddStream("garden", s)
    };
    server.StreamNoLongerNeeded += (_, e) => StopCamera();   // nobody watched for
                                                 // SourceOnDemandCloseAfter

SEVERAL SERVERS
---------------
One server takes the stream in; replicas fetch it and serve the viewers. On each
replica:
    paths:
      "~^(.+)$":
        source: rtsp://replica:PASSWORD@main.example.com:8554/$G1
        sourceOnDemand: yes
Each replica uses the main server's bandwidth once for each stream. When the
main server restarts, viewers stay connected for holdViewers and go on.

To send a viewer to the server with the most room:
    using StreamServerPicker picker = new StreamServerPicker(
    [
        new StreamServerNode("https://video1.example.com/api", "https://video1.example.com/live/{path}", "picker", "PASSWORD"),
        new StreamServerNode("https://video2.example.com/api", "https://video2.example.com/live/{path}", "picker", "PASSWORD")
    ]);
    StreamServerNode node = await picker.PickAsync("garden", cancel);
    // null: all are full, away or without the stream
    // else: redirect to node.GetViewerAddress("garden")
The user "picker" needs the permission Metrics. Room is MaxViewers minus viewers.
Viewing links work on every server that has the public key.

CONTROL API
-----------
JSON at /v3/..., with the permission Api. Lists have itemCount, pageCount, items,
and take ?page=0&itemsPerPage=100. Errors: {"status":"error","error":"..."}.
    GET    /v3/info
    GET    /v3/paths/list                       /v3/paths/get/{name}
    GET    /v3/rtsp/sessions/list               .../get/{id}
    POST   /v3/rtsp/sessions/kick/{id}          (also /v3/rtsps/...)
    GET    /v3/webm/sessions/list, .../get/{id}; POST .../kick/{id}   ADDITION
    GET    /v3/config/global/get                PATCH /v3/config/global/patch
    GET    /v3/config/path-defaults/get         PATCH .../patch
    GET    /v3/config/paths/list, .../get/{name}
    POST   /v3/config/paths/add/{name}, .../replace/{name}
    PATCH  /v3/config/paths/patch/{name}        DELETE .../delete/{name}
    GET    /v3/config/internal-users/list ...   get, add, patch, replace, delete
    POST   /v3/auth/jwks/refresh
    GET    /v3/codebrix/status?path=cam         ADDITION; permission Metrics
Changes last until the server stops; the settings file is not written. Passwords
are shown as ********.

COMPLETE EXAMPLES
=================
A console program that passes one camera on
-------------------------------------------
    using CodeBrix.VideoEncoding.StreamServer;

    StreamServerOptions options = StreamServerOptions.Parse(
        """
        webm: yes
        authInternalUsers:
        - user: camera
          pass: change-me
          permissions:
          - action: publish
        - user: any
          permissions:
          - action: read
        paths:
          garden:
        """);
    await using VideoStreamServer server = new VideoStreamServer(options);
    server.Message += (_, e) => Console.WriteLine(e.Text);
    await server.StartAsync();
    Console.WriteLine("Publish to rtsp://camera:change-me@HOST:8554/garden");
    Console.WriteLine("Watch http://HOST:8080/garden");
    await Task.Delay(Timeout.Infinite);

The application's own stream, with a login for its viewers
----------------------------------------------------------
    // "stream" is a LiveStream that the application writes packets to.
    options.Paths["mine"] = new PathOptions();
    server.AddStream("mine", stream, ViewerAccess.Login("friends", password));
    foreach (string address in server.GetViewerAddresses("mine", "192.0.2.7", "friends"))
        Console.WriteLine(address);

A server in the internet, encrypted
-----------------------------------
    options.RtspEncryption = StreamServerEncryption.Strict;
    options.RtspCertificate = ServerCertificate.FromPemFiles("fullchain.pem", "privkey.pem");
    options.PublicHost = "video.example.com";
    options.PublicHttpAddress = "https://{host}/live/{path}";
    options.PathDefaults.PublisherSetsAccess = true;
    options.Paths["all_others"] = new PathOptions();
Certificate files are read again when they change; no restart is needed.

MINIMUM VIABLE PROJECT TEMPLATE
===============================
    <Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup>
        <OutputType>Exe</OutputType>
        <TargetFramework>net10.0</TargetFramework>
        <ImplicitUsings>enable</ImplicitUsings>
      </PropertyGroup>
      <ItemGroup>
        <PackageReference Include="CodeBrix.VideoEncoding.StreamServer.MitLicenseForever" Version="*" />
      </ItemGroup>
    </Project>
Replace the asterisk with the current version. For a web application use
Sdk="Microsoft.NET.Sdk.Web" and start from the StreamServerDemo sample.

PERFORMANCE TIPS
================
- The server never decodes or encodes; what it needs is network bandwidth:
  bitrate times viewers. 2.5 Mbit/s for 40 viewers is 100 Mbit/s.
- Set MaxViewers to what the connection can carry. Too many viewers make the
  stream stutter for all; a refusal concerns one.
- Let the publisher send a key frame every 2 to 4 seconds. New viewers, and those
  who have fallen behind, begin with one.
- Fetch on demand on replicas, so that streams nobody watches cost nothing.
- Prefer HTTP(S) for viewers in the internet: it passes routers and firewalls.

COMMON PITFALLS TO AVOID
========================
- EVERYTHING ANSWERS 401. There are no users, or the user lacks the permission
  for this action. Publishing does not include watching.
- EVERYTHING ANSWERS 404. Paths is empty. Add names or "all_others".
- PUBLISHING ANSWERS 409. Somebody publishes there already and OverridePublisher
  is false, or PublisherSetsAccess protects the other one, or the path has
  another source.
- PUBLISHING ENDS AT ONCE. Only VP8 (and Opus) can be passed on. H.264 cameras
  need something that converts in between.
- PublicHttpAddress IS MISSING inside ASP.NET Core: publishers are then told
  RTSP addresses only, because the library cannot know the web address.
- A viewer's password with @ : / or ? must be percent-encoded in an address.
- WebM viewers of Webm = true have the path at the root: http://host:8080/cam.
  Inside ASP.NET Core your own route decides: /live/cam.
- NEVER write a password into a page or log together with the address; that is
  why the addresses contain {password}.
- On Debian, VLC comes without RTSP; use the HTTP address there.
- Settings from C# are copied by the constructor. Changing the object later does
  nothing; call ReloadAsync.

WHAT THIS PACKAGE DOES NOT DO
=============================
- Decode, encode, convert or record video.
- HLS, RTMP, SRT, WebRTC, multicast.
- VP9, AV1, H.264 or H.265 for publishing and RTSP; AddStream with a VP9
  LiveStream can be watched over HTTP only.
- Keep settings, users or statistics anywhere: persisting is the application's.

WORKING EXAMPLES ON GITHUB
==========================
https://github.com/ellisnet/CodeBrix.VideoEncoding.StreamServer/tree/main/
    samples/StreamServerDemo                        inside ASP.NET Core
    tests/CodeBrix.VideoEncoding.StreamServer.Tests/
        VideoStreamServerTests.cs                   publish, watch, limits,
                                                    redirects, own web server
        LoginScenarios.cs                           users, digest, publisher sets
                                                    access, viewing links
        Access/AccessControlTests.cs                tokens, OpenID Connect, login
                                                    service
        ChangeScenarios.cs                          breaks, take-over, reload
        SeveralServersScenarios.cs                  replicas, picker
        ControlApiTests.cs                          the control API
        StreamServerOptionsTests.cs                 the settings file
        ViewingLinkSignerTests.cs                   links and keys

QUICK REFERENCE CARD
====================
    options = StreamServerOptions.Load("streamserver.yml")
    options.AuthInternalUsers.Add(new StreamServerUser { User, Pass, Permissions })
    options.Paths["all_others"] = new PathOptions()
    server = new VideoStreamServer(options); await server.StartAsync()
    publish:  rtsp://user:pass@host:8554/name     rtsps://...:8322/name
    watch:    rtsp://host:8554/name   http://host:8080/name (Webm = true)
    ASP.NET:  reply = await server.AnswerWatchAsync(request, path, token)
              then status, headers, await reply.WriteBodyAsync(...)
    own:      server.AddStream(path, liveStream, viewerAccess)
    look:     GetPaths(), GetViewers(), DisconnectViewer(id)
    change:   await server.ReloadAsync(newOptions)
    links:    ViewingLinkSigner.CreateLink(address, path, validFor, viewer)
    many:     StreamServerPicker.PickAsync(path)

================================================================================
END OF AGENT-README
================================================================================
