================================================================================
EXTRAS-README: CodeBrix.VideoEncoding.StreamServer
Samples, tools and other content in this repository that is not part of a NuGet
package
================================================================================

Exactly one project is packable - src/CodeBrix.VideoEncoding.StreamServer - and
everything else listed below exists only to show, test or document it. None of
it is included in the CodeBrix.VideoEncoding.StreamServer.MitLicenseForever
package.


SAMPLE: StreamServerDemo
========================
    samples/StreamServerDemo/

A stream server inside an ASP.NET Core application. The web application answers
HTTP and HTTPS itself and passes requests for streams and for the control API on;
the stream server listens for RTSP on a port of its own.

    dotnet run --project samples/StreamServerDemo -c Release

At its first start it writes streamserver.yml into the current folder, with a new
password for the user "camera", and prints the password. Then
    publish to   rtsp://camera:PASSWORD@HOST:8554/any-name
    watch        http://HOST:8080/live/any-name   or   rtsp://HOST:8554/any-name
    ask          http://HOST:8080/api/v3/paths/list   (as "camera")
A publisher made with RtspPublisher can set ViewerAccess and gets the complete
addresses back. A publisher that cannot, like ffmpeg, needs a user with the
permission "read" in streamserver.yml before anybody can watch.

    Program.cs                    reads the settings, wires everything up
    StreamServerEndpoints.cs      passes web requests on; copy it into your own
                                  application
    StreamServerService.cs        starts and stops the server, logs its messages,
                                  and takes over changes of the settings file
    SettingsFolder.cs             makes the first settings file
    streamserver.example.yml      the settings, explained
    appsettings.json              the web server's ports; its certificate too

To run it on a server in the internet:
    dotnet publish samples/StreamServerDemo -c Release -o out
and copy "out". Open TCP 8554, UDP 8000 and 8001, and TCP 8080 in the firewall.
With a certificate, use HTTPS and rtspEncryption, so that passwords cannot be
read on the way:
    appsettings.json       "Https": { "Url": "https://*:443", "Certificate":
                           { "Path": "fullchain.pem", "KeyPath": "privkey.pem" }}
    streamserver.yml       rtspEncryption: strict
                           rtspServerCert: fullchain.pem
                           rtspServerKey: privkey.pem
                           publicHTTPAddress: https://{host}/live/{path}
    and TCP 443 and 8322 in the firewall instead of 8080, 8554, 8000 and 8001.


TEST PROJECT
============
    tests/CodeBrix.VideoEncoding.StreamServer.Tests/

xUnit v3; run it as described in MAINTAINER-README.txt (TESTING). It uses the
loopback network with free ports only, and needs no camera and no other program.

Helpers in it that are useful for trying things out:
    TestSource.cs      a live stream of made-up pictures and sound
    TestViewer.cs      an RTSP viewer that counts pictures
    TestProxy.cs       breaks connections off as a failing network does
    TokenIssuer.cs     makes tokens as a login provider does
    TestWebServer.cs   stands for a login service or a provider
================================================================================
