================================================================================
MAINTAINER-README: CodeBrix.VideoEncoding.StreamServer
Notes for people and agents MAINTAINING this repository - not for package
consumers
================================================================================

If you are CONSUMING the NuGet package, stop reading and open AGENT-README.txt
instead. Everything below is about the repository itself: how it is laid out,
how it builds, how it is tested, how it is packaged, how it works inside, and
the conventions the source follows.


PURPOSE AND SCOPE
=================
PackageId:      CodeBrix.VideoEncoding.StreamServer.MitLicenseForever
Assembly:       CodeBrix.VideoEncoding.StreamServer (net10.0)
Project:        src/CodeBrix.VideoEncoding.StreamServer/CodeBrix.VideoEncoding.StreamServer.csproj
License:        MIT (LICENSE)
Consumer doc:   AGENT-README.txt

The part of a stream server that decides: which paths exist, who may do what,
where a stream comes from, who watches it. Everything on the network - RTSP, RTP,
HTTP, WebM, TLS - is in CodeBrix.VideoEncoding.Streaming.Core, always a nuget.org
package reference. A change of a protocol belongs there.

It is an ordinary library built with the ordinary .NET SDK. No ASP.NET Core
reference: applications pass requests on, as samples/StreamServerDemo shows. All
security logic stays in the library; an application only carries data across.

In scope are HTTP, HTTPS, RTSP and RTSPS with VP8 and Opus. Settings of other
MediaMTX features are recognized and skipped with a warning (SkippedFeature.cs).


REPOSITORY LAYOUT
=================
src/CodeBrix.VideoEncoding.StreamServer/
    VideoStreamServer.cs       the public face; requests, events, reloading
    StreamServerOptions.cs, PathOptions.cs, StreamServerUser.cs ...   settings
    ViewingLinkSigner.cs       viewing links
    StreamServerPicker.cs, StreamServerNode.cs    choosing one of several servers
    ViewerAddressBuilder.cs    the addresses that publishers are told
    RunningListener.cs, ServerHandler.cs          the server's own ports
    EventQueue.cs              events one after the other, on a thread of theirs
    Settings/   the settings file (SettingNode: YAML and JSON as one tree), one
                table of names each for the server and for paths, and
                ServerSettings: the checked, compiled form of all settings
    Access/     AccessControl decides; users, tokens, key sources, login service
    Paths/      PathManager holds all live state; one LivePath for each path,
                one PathSource for what sends, one ViewerEntry for each viewer,
                SourceFetcher for streams from other servers
    Control/    the control API
    InternalsVisibleTo.cs      -> the test project
samples/StreamServerDemo/      ASP.NET Core application (EXTRAS-README.txt)
tests/CodeBrix.VideoEncoding.StreamServer.Tests/   xUnit v3 test project

Every public type is in the root namespace, so consumers need one using. The
folders' namespaces hold internal types only.

Root files: .gitignore (family canonical), .gitattributes (eol=lf), LICENSE,
README.md, AGENT-README.txt, MAINTAINER-README.txt, EXTRAS-README.txt,
README-INDEX.txt, THIRD-PARTY-NOTICES.txt, icon-codebrix-128.png, global.json,
CodeBrix.VideoEncoding.StreamServer.slnx and the 8 AI-pointer stubs
(byte-identical to CodeBrix.SkiaSvg's). The .slnx Solution Items are the
canonical ten files: .gitignore, AGENT-README.txt, EXTRAS-README.txt,
global.json, icon-codebrix-128.png, LICENSE, MAINTAINER-README.txt,
README-INDEX.txt, README.md, THIRD-PARTY-NOTICES.txt; the Samples folder holds
the sample, the Tests folder the test project. global.json selects the
Microsoft.Testing.Platform test runner and names a minimum .NET 10 SDK
("rollForward": "latestFeature", no previews): a machine without a .NET 10 SDK at
least that new gets an error from every dotnet command here.


BUILDING
========
    dotnet build --configuration Release CodeBrix.VideoEncoding.StreamServer.slnx

Expect 0 warnings and 0 errors (Debug and Release). GenerateDocumentationFile is
on, so CS1591 is fixed by writing the doc comment, never with NoWarn. The sample
needs the ASP.NET Core shared framework, which every .NET SDK contains.


TESTING
=======
xUnit v3 + SilverAssertions. The test runner IS Microsoft.Testing.Platform,
selected by the root global.json - do not delete it; without it `dotnet test`
falls back to the VSTest bridge, which fails on the .NET 10 SDK.

    dotnet test --solution CodeBrix.VideoEncoding.StreamServer.slnx -c Release

If `dotnet test --solution` reports zero tests, run the test assembly directly:

    dotnet tests/CodeBrix.VideoEncoding.StreamServer.Tests/bin/Release/net10.0/CodeBrix.VideoEncoding.StreamServer.Tests.dll

The tests run real servers on free ports of the loopback network, with real
publishers and viewers, and without a camera or another program. No coverage
collector is referenced. MaxLoginDelay (internal) switches the wait after a wrong
login off for them.

BY HAND, after a change to the sample or to a new version of Streaming.Core:
run the sample, publish with ffmpeg over TCP and over UDP, and watch over HTTP
and RTSP with ffmpeg and with VLC. Other programs write protocols differently
from our own, and the tests know only our own.
    ffmpeg -re -f lavfi -i testsrc2=s=640x360:r=30 -f lavfi -i sine=f=440:r=48000 \
      -c:v libvpx -deadline realtime -g 60 -b:v 1M -c:a libopus \
      -f rtsp -rtsp_transport tcp rtsp://camera:PASSWORD@127.0.0.1:8554/cam


PACKAGING / PUBLISHING
======================
The csproj carries the family's canonical date-stamped version block
(1.<years since 2026>.<day of year>.<minute of day>, UTC); never hardcode a
<Version>. GeneratePackageOnBuild is on, so every build drops a fresh .nupkg in
src/CodeBrix.VideoEncoding.StreamServer/bin/<Configuration>/.

The nupkg contains: lib/net10.0/CodeBrix.VideoEncoding.StreamServer.dll + .xml,
README.md, AGENT-README.txt, THIRD-PARTY-NOTICES.txt and icon-codebrix-128.png.
The LICENSE file is NOT packed (the family convention is the licence expression).
Streaming.Core has to be published first when this repository uses something new
of it. Jeremy publishes.


HOW IT WORKS
============
A REQUEST comes from a port of our own (ServerHandler) or from the application
(AnswerWatchAsync, AnswerApiAsync). The order is always: may this client do
this? - then: does the path exist? Nobody learns what exists without being
allowed to use it. A missing login is answered at once, because every player asks
without one first; a wrong one after a random wait of up to four seconds.

LOCKS. PathManager has one lock for all live state. Inside it nothing is awaited,
no callback of the application runs, and nothing of Streaming.Core that could
call back is called: such actions are collected in a list and run after the lock
is released ("after"). Events only go into the EventQueue there. StreamRequested
is the exception: it is raised on the request's thread, outside the lock.

THE LIFE OF A PATH. A LivePath exists while something is there: a source, a
fetcher, viewers, or somebody waiting. ForgetIfIdle removes it afterwards; clients
can make up names, and those must not stay in memory.

WHEN A SOURCE IS LOST its relay is completed, but its stream stays open for
holdViewers. The next source of the path gets the old relay as "previous" and
goes on with the same stream, so that viewers notice nothing but a pause. A
publisher that says goodbye (TEARDOWN) ends the stream at once.

RELOADING. ServerSettings.Create checks everything before anything is changed.
Ports are compared by Listener.Signature, paths by PathSettings (a record; what
can change without a restart is named in PathManager.NeedsRestart). A setting
that belongs to a port must be part of the signature. When the control API's own
port changes, the change is made after the answer has gone out.

LOGINS
  - Only signatures with a private key are accepted for tokens, never a shared
    secret and never "none" (TokenChecker.Algorithms).
  - A viewing link has an audience of its own, so that it can never pass as an
    ordinary token, nor the other way round.
  - Keys are fetched again for an unknown key at most every 30 seconds.
  - What a publisher wishes for its viewers (AccessGrant) is kept as a salted
    hash. Such a path ignores the rules for everybody ("any"): otherwise a
    general "everybody may watch" would defeat the publisher's password.
  - Passwords and tokens never appear in messages, exceptions or API answers.

A NEW SETTING needs: the property, one line in ServerSettingNames or
PathSettingNames (reading, writing, copying and the API follow from it), a check
in ServerSettings, a test, and a line in AGENT-README.txt.


CODING CONVENTIONS
==================
- File layout: usings at the top (System.* first, alphabetical), one blank line,
  file-scoped namespace, one blank line, the type. No global usings, no
  ImplicitUsings, no #nullable.
- Folder = namespace. Public types live at the root namespace.
- NRT is off: no `?` on reference types, no `!`. Value-type nullables are fine.
- XML doc comments on every public and protected member; no NoWarn.
- ConfigureAwait(false) on every await in the library.
- Tests: <Class>Tests.cs, *Scenarios.cs for several classes together, snake_case
  method names, //Arrange //Act //Assert in multi-statement bodies,
  SilverAssertions fluent style. Wait for a condition (Wait.cs), never for a
  fixed time.


PROVENANCE / VENDORED SOURCES
=============================
Parts follow the logic of MediaMTX, an MIT-licensed server written in Go;
THIRD-PARTY-NOTICES.txt lists them. Everything is written new in C#, so there are
no "was previously" comments. Its libraries for tokens and key sets have other
licences and were not used as a model: Microsoft.IdentityModel does that here.


NOTES
=====
- Session and connection have the same id in the control API, because a session
  lives and dies with its connection.
- A fetched source is only known to have failed after its first attempt, so a
  path that has just been added is not "failing" yet.
- mediamtx.yml writes some switches as yes and no. SettingValues.ReadSwitch takes
  those as well as true and false.


================================================================================
END OF MAINTAINER-README
================================================================================
