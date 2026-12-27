using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.VideoEncoding.StreamServer.Settings;
using CodeBrix.VideoEncoding.Streaming.Core;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>
/// All settings of a <see cref="VideoStreamServer" />. Fill them in from C#, from a settings file with <see cref="Load" />,
/// or from a file first and C# afterwards.
/// </summary>
/// <remarks>
/// <para>Each description names the setting's name in a settings file.</para>
/// <para>
/// Nobody may do anything until users, a token issuer or a check of your own are set up. Ports are opened on every network
/// unless an address names one: <c>:8554</c> means everywhere, <c>127.0.0.1:8554</c> this computer only.
/// </para>
/// </remarks>
public sealed class StreamServerOptions
{
    /// <summary>
    /// How long a publisher or a source may send nothing before it counts as lost, and how long web requests of the server
    /// itself may take (<c>readTimeout</c>). Default 10 seconds.
    /// </summary>
    public TimeSpan ReadTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>How long a viewer may accept nothing before it is disconnected (<c>writeTimeout</c>). Default 10 seconds.</summary>
    public TimeSpan WriteTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The largest UDP packet, without its headers (<c>udpMaxPayloadSize</c>). Default 1200 bytes, which also fits through
    /// tunnels and private networks.
    /// </summary>
    public int UdpMaxPayloadSize { get; set; } = 1200;

    /// <summary>
    /// The most viewers on the whole server at one time (<c>maxViewers</c>, an addition of this server). 0 (the default)
    /// means no limit. <see cref="StreamServerPicker" /> uses it to find a server with room.
    /// </summary>
    public int MaxViewers { get; set; }

    /// <summary>
    /// How long viewers stay connected when a stream breaks off, so that they go on by themselves once it is back
    /// (<c>holdViewers</c>, an addition of this server). Default 20 seconds; zero disconnects them at once. A publisher that
    /// ends its stream on purpose ends it for the viewers at once.
    /// </summary>
    public TimeSpan HoldViewers { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>Who checks logins (<c>authMethod</c>). Default <see cref="StreamServerAuthMethod.Internal" />.</summary>
    public StreamServerAuthMethod AuthMethod { get; set; }

    /// <summary>The users for <see cref="StreamServerAuthMethod.Internal" /> (<c>authInternalUsers</c>).</summary>
    public IList<StreamServerUser> AuthInternalUsers { get; } = new List<StreamServerUser>();

    /// <summary>
    /// The address that is asked with <see cref="StreamServerAuthMethod.Http" /> (<c>authHTTPAddress</c>). It gets a POST with
    /// a JSON object: <c>ip, user, password, token, action, path, protocol, id, query, userAgent</c>. An answer with a status
    /// of 200 to 299 means yes. It may contain <c>{"expireAt": "2030-01-31T12:00:00Z"}</c>.
    /// </summary>
    public string AuthHttpAddress { get; set; }

    /// <summary>The SHA-256 fingerprint of that server's certificate, when it is self-made (<c>authHTTPFingerprint</c>).</summary>
    public string AuthHttpFingerprint { get; set; }

    /// <summary>What is allowed to everybody without asking the address (<c>authHTTPExclude</c>).</summary>
    public IList<StreamPermission> AuthHttpExclude { get; } = new List<StreamPermission>();

    /// <summary>Where the public keys for checking tokens are (<c>authJWTJWKS</c>), a JSON web key set.</summary>
    public string AuthJwtJwks { get; set; }

    /// <summary>The SHA-256 fingerprint of that server's certificate, when it is self-made (<c>authJWTJWKSFingerprint</c>).</summary>
    public string AuthJwtJwksFingerprint { get; set; }

    /// <summary>
    /// The address of an OpenID Connect provider's description, or the provider's own address
    /// (<c>authJWTOpenIDConfiguration</c>, an addition of this server). Keys and issuer are taken from there.
    /// </summary>
    public string AuthJwtOpenIdConfiguration { get; set; }

    /// <summary>
    /// Public keys for checking tokens, as PEM text or paths of PEM files (<c>authJWTPublicKeys</c>, an addition of this server).
    /// </summary>
    public IList<string> AuthJwtPublicKeys { get; } = new List<string>();

    /// <summary>
    /// The claim with the permissions (<c>authJWTClaimKey</c>): a list like <c>[{"action": "read", "path": "cam"}]</c>.
    /// Default <c>mediamtx_permissions</c>.
    /// </summary>
    public string AuthJwtClaimKey { get; set; } = "mediamtx_permissions";

    /// <summary>What is allowed to everybody without a token (<c>authJWTExclude</c>).</summary>
    public IList<StreamPermission> AuthJwtExclude { get; } = new List<StreamPermission>();

    /// <summary>The issuer a token must have (<c>authJWTIssuer</c>), or null to take any.</summary>
    public string AuthJwtIssuer { get; set; }

    /// <summary>
    /// The audience a token must have (<c>authJWTAudience</c>), or null to take any. Set it whenever the provider issues
    /// tokens for other applications too.
    /// </summary>
    public string AuthJwtAudience { get; set; }

    /// <summary>
    /// Whether a token may stand in the address of a web request, as <c>?token=</c> (<c>authJWTInHTTPQuery</c>). Default true,
    /// because players have no other way. With RTSP it always may.
    /// </summary>
    public bool AuthJwtInHttpQuery { get; set; } = true;

    /// <summary>
    /// Claims a token must have (<c>authJWTRequiredClaims</c>, an addition of this server): the name, and the values of which
    /// one is needed. A name like <c>realm_access.roles</c> looks inside.
    /// </summary>
    public IDictionary<string, IList<string>> AuthJwtRequiredClaims { get; } = new Dictionary<string, IList<string>>(StringComparer.Ordinal);

    /// <summary>
    /// What a valid token without the permissions claim allows (<c>authJWTDefaultPermissions</c>, an addition of this server),
    /// for providers that cannot issue that claim. Default nothing.
    /// </summary>
    public IList<StreamPermission> AuthJwtDefaultPermissions { get; } = new List<StreamPermission>();

    /// <summary>
    /// Whether somebody is disconnected when the token runs out (<c>authDisconnectOnExpiry</c>, an addition of this server).
    /// Default false: the token's time limits starting to watch, not watching.
    /// </summary>
    public bool AuthDisconnectOnExpiry { get; set; }

    /// <summary>
    /// The public keys of <see cref="ViewingLinkSigner" />s whose links work here, as PEM text or paths of PEM files
    /// (<c>viewingLinkPublicKeys</c>, an addition of this server). They work beside every <see cref="AuthMethod" />.
    /// </summary>
    public IList<string> ViewingLinkPublicKeys { get; } = new List<string>();

    /// <summary>
    /// A check of the application's own, or null. With <see cref="StreamServerAuthMethod.Application" /> it decides alone;
    /// with the other methods it is asked after they have said yes, and can still say no. Not possible in a settings file.
    /// </summary>
    public Func<StreamServerAccess, CancellationToken, ValueTask<bool>> AccessCheck { get; set; }

    /// <summary>
    /// Whether the server opens a port of its own for the control API (<c>api</c>). Default false. Inside an ASP.NET Core
    /// application, pass requests to <see cref="VideoStreamServer.AnswerApiAsync" /> instead.
    /// </summary>
    public bool Api { get; set; }

    /// <summary>The address of that port (<c>apiAddress</c>). Default <c>:9997</c>.</summary>
    public string ApiAddress { get; set; } = ":9997";

    /// <summary>Whether it speaks HTTPS (<c>apiEncryption</c>). Default false.</summary>
    public bool ApiEncryption { get; set; }

    /// <summary>The path of its private key, a PEM file (<c>apiServerKey</c>). Default <c>server.key</c>.</summary>
    public string ApiServerKey { get; set; } = "server.key";

    /// <summary>The path of its certificate, a PEM file (<c>apiServerCert</c>). Default <c>server.crt</c>.</summary>
    public string ApiServerCert { get; set; } = "server.crt";

    /// <summary>Its certificate from C#, used instead of the two files; or null.</summary>
    public ServerCertificate ApiCertificate { get; set; }

    /// <summary>
    /// Addresses and networks of proxies whose <c>X-Forwarded-For</c> is believed (<c>apiTrustedProxies</c>).
    /// </summary>
    public IList<string> ApiTrustedProxies { get; } = new List<string>();

    /// <summary>Whether RTSP is on (<c>rtsp</c>). Default true.</summary>
    public bool Rtsp { get; set; } = true;

    /// <summary>How media may travel (<c>rtspTransports</c>). Default both.</summary>
    public StreamServerTransports RtspTransports { get; set; } = StreamServerTransports.Tcp | StreamServerTransports.Udp;

    /// <summary>Whether RTSP is encrypted (<c>rtspEncryption</c>). Default <see cref="StreamServerEncryption.No" />.</summary>
    public StreamServerEncryption RtspEncryption { get; set; }

    /// <summary>The address for <c>rtsp://</c> (<c>rtspAddress</c>). Default <c>:8554</c>.</summary>
    public string RtspAddress { get; set; } = ":8554";

    /// <summary>The address for <c>rtsps://</c> (<c>rtspsAddress</c>). Default <c>:8322</c>.</summary>
    public string RtspsAddress { get; set; } = ":8322";

    /// <summary>The UDP address for media (<c>rtpAddress</c>), with an even port number. Default <c>:8000</c>.</summary>
    public string RtpAddress { get; set; } = ":8000";

    /// <summary>The UDP address for reports (<c>rtcpAddress</c>), the port after the media port. Default <c>:8001</c>.</summary>
    public string RtcpAddress { get; set; } = ":8001";

    /// <summary>The path of the private key, a PEM file (<c>rtspServerKey</c>). Default <c>server.key</c>.</summary>
    public string RtspServerKey { get; set; } = "server.key";

    /// <summary>The path of the certificate, a PEM file (<c>rtspServerCert</c>). Default <c>server.crt</c>.</summary>
    public string RtspServerCert { get; set; } = "server.crt";

    /// <summary>The certificate from C#, used instead of the two files; or null.</summary>
    public ServerCertificate RtspCertificate { get; set; }

    /// <summary>How RTSP clients may log in (<c>rtspAuthMethods</c>). Default <see cref="RtspLoginMethods.Basic" />.</summary>
    /// <remarks>Digest works with plain user names and passwords in <see cref="AuthInternalUsers" /> only.</remarks>
    public RtspLoginMethods RtspAuthMethods { get; set; } = RtspLoginMethods.Basic;

    /// <summary>
    /// Whether the server opens a port of its own for watching over HTTP (<c>webm</c>, an addition of this server). Default
    /// false. Inside an ASP.NET Core application, pass requests to <see cref="VideoStreamServer.AnswerWatchAsync" /> instead.
    /// </summary>
    public bool Webm { get; set; }

    /// <summary>The address of that port (<c>webmAddress</c>). Default <c>:8080</c>.</summary>
    public string WebmAddress { get; set; } = ":8080";

    /// <summary>Whether it speaks HTTPS (<c>webmEncryption</c>). Default false.</summary>
    public bool WebmEncryption { get; set; }

    /// <summary>The path of its private key, a PEM file (<c>webmServerKey</c>). Default <c>server.key</c>.</summary>
    public string WebmServerKey { get; set; } = "server.key";

    /// <summary>The path of its certificate, a PEM file (<c>webmServerCert</c>). Default <c>server.crt</c>.</summary>
    public string WebmServerCert { get; set; } = "server.crt";

    /// <summary>Its certificate from C#, used instead of the two files; or null.</summary>
    public ServerCertificate WebmCertificate { get; set; }

    /// <summary>
    /// Addresses and networks of proxies whose <c>X-Forwarded-For</c> is believed (<c>webmTrustedProxies</c>).
    /// </summary>
    public IList<string> WebmTrustedProxies { get; } = new List<string>();

    /// <summary>
    /// The server's name in the addresses that a publisher is told for its viewers (<c>publicHost</c>, an addition of this
    /// server), for example <c>video.example.com</c>. Null (the default) uses the name the publisher itself used.
    /// </summary>
    public string PublicHost { get; set; }

    /// <summary>
    /// The address at which an ASP.NET Core application passes viewers on to this server, with <c>{path}</c> for the path
    /// (<c>publicHTTPAddress</c>, an addition of this server), for example <c>https://video.example.com/live/{path}</c>.
    /// Publishers are told it for their viewers. <c>{host}</c> stands for <see cref="PublicHost" />.
    /// </summary>
    public string PublicHttpAddress { get; set; }

    /// <summary>What holds for every path that does not say otherwise (<c>pathDefaults</c>).</summary>
    public PathOptions PathDefaults { get; private set; } = new PathOptions();

    /// <summary>
    /// The paths (<c>paths</c>). A key is a path like <c>cam</c> or <c>floor1/cam</c>, a regular expression after a tilde
    /// (<c>~^cam(.+)$</c>), or <c>all_others</c>. Only paths that are listed or matched here exist.
    /// </summary>
    public IDictionary<string, PathOptions> Paths { get; private set; } = new Dictionary<string, PathOptions>(StringComparer.Ordinal);

    /// <summary>
    /// How viewers are treated, or null for the defaults: how far behind one may fall, for example. Name, size, codec, sound
    /// and time limit are filled in by the server.
    /// </summary>
    public LiveStreamOptions StreamOptions { get; set; }

    /// <summary>
    /// What the settings file contained that has no effect here, each described once. The server repeats it as messages when it
    /// starts.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; private set; } = [];

    /// <summary>The longest random wait after a wrong login.</summary>
    internal TimeSpan MaxLoginDelay { get; set; } = TimeSpan.FromSeconds(4);

    /// <summary>Reads a settings file in the format of <c>mediamtx.yml</c>, with the same names.</summary>
    /// <param name="path">The path of the file. File names inside it are relative to its folder.</param>
    /// <returns>The settings. Change them from C# as you like.</returns>
    /// <exception cref="StreamServerSettingsException">
    /// The file is not valid YAML, or a setting is unknown or unusable. The message names the line.
    /// </exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static StreamServerOptions Load(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string full = Path.GetFullPath(path);
        return SettingsFile.Read(File.ReadAllText(full), Path.GetDirectoryName(full));
    }

    /// <summary>Reads settings from text in the format of a settings file.</summary>
    /// <param name="yaml">The text.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="StreamServerSettingsException">
    /// The text is not valid YAML, or a setting is unknown or unusable. The message names the line.
    /// </exception>
    public static StreamServerOptions Parse(string yaml)
    {
        ArgumentNullException.ThrowIfNull(yaml);
        return SettingsFile.Read(yaml, null);
    }

    /// <summary>The folder that file names are relative to; null for the current one.</summary>
    internal string BaseFolder { get; init; }

    /// <summary>The line of each setting that came from a file, for error messages.</summary>
    internal Dictionary<string, int> Lines { get; private set; } = new Dictionary<string, int>(StringComparer.Ordinal);

    internal void SetWarnings(IReadOnlyList<string> warnings) => Warnings = warnings;

    internal StreamServerOptions Copy()
    {
        StreamServerOptions copy = new StreamServerOptions { BaseFolder = BaseFolder };
        foreach (ISetting<StreamServerOptions> setting in ServerSettingNames.All) setting.Copy(this, copy);
        copy.AccessCheck = AccessCheck;
        copy.ApiCertificate = ApiCertificate;
        copy.RtspCertificate = RtspCertificate;
        copy.WebmCertificate = WebmCertificate;
        copy.StreamOptions = StreamOptions;
        copy.MaxLoginDelay = MaxLoginDelay;
        copy.Warnings = Warnings;
        copy.Lines = new Dictionary<string, int>(Lines, StringComparer.Ordinal);
        copy.PathDefaults = (PathDefaults ?? new PathOptions()).Copy();
        copy.Paths = new Dictionary<string, PathOptions>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, PathOptions> path in Paths) copy.Paths[path.Key] = path.Value?.Copy() ?? new PathOptions();
        return copy;
    }
}
