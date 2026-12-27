# CodeBrix.VideoEncoding.StreamServer

A live video stream server for .NET applications: it takes a stream in once and passes it on to many viewers, who watch in VLC, a web page or another player over HTTP, HTTPS, RTSP or RTSPS. It checks who may publish and who may watch, tells publishers the addresses for their viewers, and lets several servers share the audience of one stream.
CodeBrix.VideoEncoding.StreamServer is provided as a .NET 10 library and associated `CodeBrix.VideoEncoding.StreamServer.MitLicenseForever` NuGet package.

CodeBrix.VideoEncoding.StreamServer supports applications and assemblies that target Microsoft .NET version 10.0 and later.
Microsoft .NET version 10.0 is a Long-Term Supported (LTS) version of .NET, and was released on Nov 11, 2025; and will be actively supported by Microsoft until Nov 14, 2028.
Please update your C#/.NET code and projects to the latest LTS version of Microsoft .NET.

## Installation

```
dotnet add package CodeBrix.VideoEncoding.StreamServer.MitLicenseForever
```

Note that the NuGet package ID and the namespace are different - there is no package named plain `CodeBrix.VideoEncoding.StreamServer`:

* NuGet package ID: `CodeBrix.VideoEncoding.StreamServer.MitLicenseForever`
* Assembly and primary namespace: `CodeBrix.VideoEncoding.StreamServer` - i.e. `using CodeBrix.VideoEncoding.StreamServer;`

XML documentation (IntelliSense) ships alongside the assembly.

The packages it needs arrive automatically: `CodeBrix.VideoEncoding.Streaming.Core.MitLicenseForever`, `CodeBrix.YamlParse.MitLicenseForever` and `Microsoft.IdentityModel.Protocols.OpenIdConnect`. It is a library, not a program, and does not need ASP.NET Core itself.

## CodeBrix.VideoEncoding.StreamServer supports:

* One stream in, many viewers out: VP8 video and Opus sound, passed on without encoding again
* Watching over HTTP and HTTPS as live WebM (VLC, web pages) and over RTSP and RTSPS (VLC and other players), on TCP or UDP
* Publishing over RTSP and RTSPS, from the `RtspPublisher` of `CodeBrix.VideoEncoding.Streaming.Core`, from cameras and from tools like ffmpeg
* Streams that the application itself makes, started only when somebody asks for them if you like
* Publishing without looking anything up: the publisher names its stream, lets everybody watch or sets a user name and password for its viewers, and gets the complete viewing addresses back
* Paths with names, regular expressions, limits, redirects and fallbacks
* Logins with user names and passwords, JSON web tokens, OpenID Connect providers, a login service of your own, or a check in C#
* Viewing links that are valid for one stream and a limited time
* Several servers for one stream: replicas that fetch it from the main server, a picker that finds the server with the most room, and viewers who stay connected while a server restarts
* Settings from C#, or from a YAML file in the format of `mediamtx.yml`
* Changing the settings while running, without disturbing those whom the change does not concern
* A control API in JSON, and .NET events for streams, viewers and messages
* Working inside an ASP.NET Core application, or alone with ports of its own

## Sample Code

### A server in a few lines

```csharp
using CodeBrix.VideoEncoding.StreamServer;

StreamServerOptions options = new StreamServerOptions
{
    Webm = true   // watching over HTTP on port 8080; RTSP on port 8554 is on already
};

StreamServerUser camera = new StreamServerUser { User = "camera", Pass = "a long password" };
camera.Permissions.Add(new StreamPermission(StreamServerAction.Publish));
options.AuthInternalUsers.Add(camera);

StreamServerUser everybody = new StreamServerUser { User = "any" };
everybody.Permissions.Add(new StreamPermission(StreamServerAction.Read));
options.AuthInternalUsers.Add(everybody);

options.Paths["all_others"] = new PathOptions();   // any name is accepted

await using VideoStreamServer server = new VideoStreamServer(options);
server.Message += (_, e) => Console.WriteLine($"{e.Level}: {e.Text}");
await server.StartAsync();
Console.ReadLine();
```

Publish to `rtsp://camera:a%20long%20password@server:8554/garden`, and watch `http://server:8080/garden` or `rtsp://server:8554/garden`.

### Settings from a file

```csharp
StreamServerOptions options = StreamServerOptions.Load("streamserver.yml");
await using VideoStreamServer server = new VideoStreamServer(options);
await server.StartAsync();

// Later, when the file has changed:
await server.ReloadAsync(StreamServerOptions.Load("streamserver.yml"));
```

### Publishing, and learning where to watch

With `publisherSetsAccess` switched on for a path, the publishing application decides about its viewers and is told the addresses to show on its screen:

```csharp
using CodeBrix.VideoEncoding.Streaming.Core;

// "stream" is the LiveStream that the application writes its encoded packets to.
await using RtspPublisher publisher = new RtspPublisher(stream, "rtsps://video.example.com:8322/aquariumcam2", new RtspPublisherOptions
{
    UserName = "camera",
    Password = "a long password",
    ViewerAccess = ViewerAccess.Login("friends", "their password")   // or ViewerAccess.Anonymous
});
publisher.StateChanged += (_, _) =>
{
    // For example https://friends:{password}@video.example.com/live/aquariumcam2
    if (publisher.State == RtspPublisherState.Publishing) Console.WriteLine(string.Join('\n', publisher.ViewerAddresses));
};
publisher.Start();
```

### A viewing link for one hour

```csharp
using ViewingLinkSigner signer = ViewingLinkSigner.FromPrivateKeyFile("links.key");
string link = signer.CreateLink("https://video.example.com/live/{path}", "garden", TimeSpan.FromHours(1), "customer 17");
```

The servers know the public key only (`viewingLinkPublicKeys`), so that they can check links but not make any.

### Inside an ASP.NET Core application

The application keeps its own web server, certificates and pages, and passes requests for streams on. The `StreamServerDemo` sample is a complete one, ready to be copied:
https://github.com/ellisnet/CodeBrix.VideoEncoding.StreamServer/tree/main/samples/StreamServerDemo

## Documentation

The NuGet package includes `AGENT-README.txt`, a complete API reference and usage guide written for AI coding agents - point your agent at that file when it is writing code against this library.

Additional sample code and usage examples are available in the `CodeBrix.VideoEncoding.StreamServer.Tests` project:
https://github.com/ellisnet/CodeBrix.VideoEncoding.StreamServer/tree/main/tests/CodeBrix.VideoEncoding.StreamServer.Tests

## License

CodeBrix.VideoEncoding.StreamServer is licensed under the MIT License - see the
[LICENSE](https://github.com/ellisnet/CodeBrix.VideoEncoding.StreamServer/blob/main/LICENSE) file.

For licensing and provenance information about the open source code included in
this package, see [THIRD-PARTY-NOTICES.txt](https://github.com/ellisnet/CodeBrix.VideoEncoding.StreamServer/blob/main/THIRD-PARTY-NOTICES.txt).
