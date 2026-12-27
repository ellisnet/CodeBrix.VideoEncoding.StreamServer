using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using CodeBrix.VideoEncoding.Streaming.Core;
using CodeBrix.VideoEncoding.StreamServer.Access;
using CodeBrix.VideoEncoding.StreamServer.Paths;
using Microsoft.IdentityModel.Tokens;

namespace CodeBrix.VideoEncoding.StreamServer.Settings;

/// <summary>Options that have been checked and made ready for use. They never change; a reload makes new ones.</summary>
internal sealed class ServerSettings
{
    private const int MaxViewersPerPort = 10000;

    private ServerSettings(StreamServerOptions options)
    {
        Options = options;
    }

    /// <summary>A private copy.</summary>
    public StreamServerOptions Options { get; }

    public IReadOnlyList<UserRule> Users { get; private set; }

    public IReadOnlyList<PermissionRule> HttpExclude { get; private set; }

    public IReadOnlyList<PermissionRule> JwtExclude { get; private set; }

    public IReadOnlyList<PermissionRule> JwtDefaultPermissions { get; private set; }

    public IReadOnlyList<SecurityKey> JwtKeys { get; private set; }

    public IReadOnlyList<SecurityKey> ViewingLinkKeys { get; private set; }

    public IReadOnlyList<AddressRange> ApiTrustedProxies { get; private set; }

    public IReadOnlyList<AddressRange> WebmTrustedProxies { get; private set; }

    public PathTable Paths { get; private set; }

    public IReadOnlyList<Listener> Listeners { get; private set; }

    /// <exception cref="StreamServerSettingsException">Something cannot be used.</exception>
    public static ServerSettings Create(StreamServerOptions given)
    {
        ServerSettings settings = new ServerSettings(given.Copy());
        settings.CheckNumbers();
        settings.CheckLogins();
        settings.Paths = settings.CreatePaths();
        settings.Listeners = settings.CreateListeners();
        return settings;
    }

    public Listener FindListener(ListenerKind kind)
    {
        foreach (Listener listener in Listeners)
        {
            if (listener.Kind == kind) return listener;
        }

        return null;
    }

    private void CheckNumbers()
    {
        CheckTime("readTimeout", Options.ReadTimeout, TimeSpan.FromMilliseconds(100), TimeSpan.FromHours(1));
        CheckTime("writeTimeout", Options.WriteTimeout, TimeSpan.FromMilliseconds(100), TimeSpan.FromHours(1));
        CheckTime("holdViewers", Options.HoldViewers, TimeSpan.Zero, TimeSpan.FromHours(1));
        if (Options.UdpMaxPayloadSize is < 256 or > 65000) throw Fail("udpMaxPayloadSize", "It must be 256 to 65000 bytes.");
        if (Options.MaxViewers < 0) throw Fail("maxViewers", "It must be 0 (no limit) or more.");
    }

    private void CheckTime(string name, TimeSpan value, TimeSpan min, TimeSpan max)
    {
        if (value < min || value > max) throw Fail(name, $"It must be {SettingValues.FormatDuration(min)} to {SettingValues.FormatDuration(max)}.");
    }

    private void CheckLogins()
    {
        List<UserRule> users = new List<UserRule>();
        for (int i = 0; i < Options.AuthInternalUsers.Count; i++)
            users.Add(CreateUser(Options.AuthInternalUsers[i], string.Create(CultureInfo.InvariantCulture, $"authInternalUsers[{i + 1}]")));
        Users = users;
        HttpExclude = CreatePermissions("authHTTPExclude", Options.AuthHttpExclude);
        JwtExclude = CreatePermissions("authJWTExclude", Options.AuthJwtExclude);
        JwtDefaultPermissions = CreatePermissions("authJWTDefaultPermissions", Options.AuthJwtDefaultPermissions);
        JwtKeys = ReadKeys("authJWTPublicKeys", Options.AuthJwtPublicKeys);
        ViewingLinkKeys = ReadKeys("viewingLinkPublicKeys", Options.ViewingLinkPublicKeys);
        ApiTrustedProxies = CreateRanges("apiTrustedProxies", Options.ApiTrustedProxies);
        WebmTrustedProxies = CreateRanges("webmTrustedProxies", Options.WebmTrustedProxies);
        CheckFingerprint("authHTTPFingerprint", Options.AuthHttpFingerprint);
        CheckFingerprint("authJWTJWKSFingerprint", Options.AuthJwtJwksFingerprint);
        CheckWebAddress("authHTTPAddress", Options.AuthHttpAddress);
        CheckWebAddress("authJWTJWKS", Options.AuthJwtJwks);
        CheckWebAddress("authJWTOpenIDConfiguration", Options.AuthJwtOpenIdConfiguration);

        switch (Options.AuthMethod)
        {
            case StreamServerAuthMethod.Internal:
                break;
            case StreamServerAuthMethod.Http:
                if (Options.AuthHttpAddress == null) throw Fail("authHTTPAddress", "\"authMethod: http\" needs the address to ask.", "authMethod");
                break;
            case StreamServerAuthMethod.Jwt:
                if (Options.AuthJwtJwks == null && Options.AuthJwtOpenIdConfiguration == null && JwtKeys.Count == 0)
                    throw Fail("authJWTJWKS", "\"authMethod: jwt\" needs keys: authJWTJWKS, authJWTOpenIDConfiguration or authJWTPublicKeys.", "authMethod");
                if (string.IsNullOrEmpty(Options.AuthJwtClaimKey)) throw Fail("authJWTClaimKey", "The name of the claim with the permissions is missing.");
                break;
            case StreamServerAuthMethod.Application:
                if (Options.AccessCheck == null) throw Fail("authMethod", "\"application\" needs an AccessCheck, which only the application itself can set.");
                break;
            default:
                throw Fail("authMethod", "This method is unknown.");
        }

        if ((Options.RtspAuthMethods & ~(RtspLoginMethods.Basic | RtspLoginMethods.Digest)) != 0 || Options.RtspAuthMethods == 0)
            throw Fail("rtspAuthMethods", "Choose basic, digest or both.");
        if (!Options.Rtsp || !Options.RtspAuthMethods.HasFlag(RtspLoginMethods.Digest)) return;

        // A digest can only be checked by somebody who has the password itself.
        if (Options.AuthMethod != StreamServerAuthMethod.Internal) throw Fail("rtspAuthMethods", "digest works with \"authMethod: internal\" only.");
        for (int i = 0; i < users.Count; i++)
        {
            if (!users[i].IsAnyone && (users[i].Name.IsHashed || users[i].Password is { IsHashed: true }))
                throw Fail("rtspAuthMethods", "digest needs user names and passwords that are not hashed.");
        }
    }

    private UserRule CreateUser(StreamServerUser user, string name)
    {
        if (user == null || string.IsNullOrEmpty(user.User)) throw Fail(name, "The user name is missing. \"any\" means everybody.", "authInternalUsers");
        try
        {
            return new UserRule
            {
                Name = user.User == UserRule.Anyone ? null : StoredCredential.Parse(user.User),
                Password = string.IsNullOrEmpty(user.Pass) ? null : StoredCredential.Parse(user.Pass),
                Addresses = CreateRanges(name + ".ips", user.Ips, "authInternalUsers"),
                Permissions = CreatePermissions(name + ".permissions", user.Permissions, "authInternalUsers")
            };
        }
        catch (FormatException e)
        {
            throw Fail(name, e.Message, "authInternalUsers");
        }
    }

    private List<PermissionRule> CreatePermissions(string name, IList<StreamPermission> permissions, string lineOf = null)
    {
        List<PermissionRule> rules = new List<PermissionRule>();
        foreach (StreamPermission permission in permissions)
        {
            if (permission == null) throw Fail(name, "An entry is missing.", lineOf);
            try
            {
                rules.Add(new PermissionRule(permission));
            }
            catch (FormatException e)
            {
                throw Fail(name, e.Message, lineOf);
            }
        }

        return rules;
    }

    private List<AddressRange> CreateRanges(string name, IList<string> texts, string lineOf = null)
    {
        List<AddressRange> ranges = new List<AddressRange>();
        foreach (string text in texts)
        {
            if (!AddressRange.TryParse(text, out AddressRange range))
                throw Fail(name, $"\"{text}\" is neither an address like 192.0.2.7 nor a network like 192.0.2.0/24.", lineOf);
            ranges.Add(range);
        }

        return ranges;
    }

    private List<SecurityKey> ReadKeys(string name, IList<string> texts)
    {
        List<SecurityKey> keys = new List<SecurityKey>();
        foreach (string text in texts)
        {
            try
            {
                keys.AddRange(PublicKeyFile.Read(text ?? string.Empty, Options.BaseFolder));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
            {
                throw Fail(name, e.Message);
            }
        }

        return keys;
    }

    private void CheckFingerprint(string name, string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        try
        {
            ServiceClient.ParseFingerprint(text);
        }
        catch (FormatException e)
        {
            throw Fail(name, e.Message);
        }
    }

    private void CheckWebAddress(string name, string text)
    {
        if (text == null) return;
        if (!Uri.TryCreate(text, UriKind.Absolute, out Uri address) || address.Scheme is not ("http" or "https"))
            throw Fail(name, "An address that begins with https:// or http:// is expected here.");
    }

    private PathTable CreatePaths()
    {
        List<PathRule> rules = new List<PathRule>();
        foreach (KeyValuePair<string, PathOptions> path in Options.Paths) rules.Add(CreatePath(path.Key, path.Value));
        return new PathTable(rules);
    }

    private PathRule CreatePath(string name, PathOptions path)
    {
        string fullName = "paths." + name;
        Regex pattern = null;
        if (name is "all" or "all_others") pattern = PathPattern.Compile("^.*$");
        else if (name.StartsWith('~'))
        {
            try
            {
                pattern = PathPattern.Compile(name.Substring(1));
            }
            catch (FormatException e)
            {
                throw Fail(fullName, e.Message);
            }
        }
        else if (PathName.FindProblem(name) is string problem)
        {
            throw Fail(fullName, problem);
        }

        PathOptions merged = PathSettingNames.Merge(path, Options.PathDefaults);
        PathSettings settings = new PathSettings
        {
            Name = name,
            Kind = merged.Source switch { "publisher" => PathKind.Publisher, "redirect" => PathKind.Redirect, _ => PathKind.Fetched },
            Source = merged.Source,
            SourceFingerprint = merged.SourceFingerprint,
            OnDemand = merged.SourceOnDemand.GetValueOrDefault(),
            StartTimeout = merged.SourceOnDemandStartTimeout.GetValueOrDefault(),
            CloseAfter = merged.SourceOnDemandCloseAfter.GetValueOrDefault(),
            MaxReaders = merged.MaxReaders.GetValueOrDefault(),
            OverridePublisher = merged.OverridePublisher.GetValueOrDefault(),
            SourceOverUdp = merged.SourceOverUdp.GetValueOrDefault(),
            Redirect = merged.SourceRedirect,
            Fallback = merged.Fallback,
            PublisherSetsAccess = merged.PublisherSetsAccess.GetValueOrDefault()
        };

        if (settings.MaxReaders < 0) throw FailPath(name, "maxReaders", "It must be 0 (no limit) or more.");
        if (settings.StartTimeout <= TimeSpan.Zero || settings.StartTimeout > TimeSpan.FromHours(1))
            throw FailPath(name, "sourceOnDemandStartTimeout", "It must be more than nothing, and at most one hour.");
        if (settings.CloseAfter < TimeSpan.Zero) throw FailPath(name, "sourceOnDemandCloseAfter", "It cannot be negative.");
        if (settings.Kind == PathKind.Redirect && settings.Redirect == null) throw FailPath(name, "sourceRedirect", "\"source: redirect\" needs to know where to.", "source");
        CheckRedirect(name, "sourceRedirect", settings.Kind == PathKind.Redirect ? settings.Redirect : null);
        CheckRedirect(name, "fallback", settings.Fallback);
        if (settings.Kind == PathKind.Fetched) CheckSource(name, settings, pattern != null);
        if (settings.PublisherSetsAccess && settings.Kind == PathKind.Publisher && Options.Rtsp && Options.RtspAuthMethods.HasFlag(RtspLoginMethods.Digest))
            throw FailPath(name, "publisherSetsAccess", "It needs \"rtspAuthMethods: [basic]\", because the passwords of viewers are not kept in readable form.");
        return new PathRule(settings, pattern);
    }

    private void CheckSource(string name, PathSettings settings, bool isPattern)
    {
        if (!settings.Source.StartsWith("rtsp://", StringComparison.OrdinalIgnoreCase) && !settings.Source.StartsWith("rtsps://", StringComparison.OrdinalIgnoreCase))
        {
            throw FailPath(name, "source", "\"publisher\", \"redirect\" or an address that begins with rtsp:// or rtsps:// is expected here. Other kinds of sources are not available.");
        }

        if (isPattern && !settings.OnDemand)
            throw FailPath(name, "sourceOnDemand", "It must be true for a group of paths, because the server cannot know which of them exist.", "source");

        try
        {
            string example = Regex.Replace(settings.Source, @"\$G[0-9]+", "x").Replace("$MTX_QUERY", string.Empty, StringComparison.Ordinal);
            _ = new RtspReceiver(example, new RtspReceiverOptions { UseUdp = settings.SourceOverUdp, ServerCertificateFingerprint = settings.SourceFingerprint });
        }
        catch (Exception e) when (e is ArgumentException or FormatException)
        {
            throw FailPath(name, "source", e.Message);
        }
    }

    private void CheckRedirect(string name, string setting, string target)
    {
        if (target == null) return;
        if (target.StartsWith('/'))
        {
            string path = Regex.Replace(target.Substring(1), @"\$G[0-9]+", "x");
            int query = path.IndexOf('?');
            if (PathName.FindProblem(query < 0 ? path : path.Substring(0, query)) is string problem) throw FailPath(name, setting, problem);
            return;
        }

        bool isAddress = Uri.TryCreate(target, UriKind.Absolute, out Uri address) && (address.Scheme is "rtsp" or "rtsps" or "http" or "https");
        if (!isAddress) throw FailPath(name, setting, "Another path like /other, or a complete address, is expected here.");
        foreach (char c in target)
        {
            if (c <= ' ' || c > '~') throw FailPath(name, setting, "An address must be plain ASCII without spaces.");
        }
    }

    private List<Listener> CreateListeners()
    {
        List<Listener> listeners = new List<Listener>();
        if (Options.Rtsp) AddRtsp(listeners);
        if (Options.Webm)
        {
            listeners.Add(CreateListener(
                ListenerKind.Webm, "webmAddress", Options.WebmAddress, Options.WebmEncryption, Options.WebmCertificate, "webm", Options.WebmServerCert, Options.WebmServerKey));
        }

        if (Options.Api)
        {
            listeners.Add(CreateListener(
                ListenerKind.Api, "apiAddress", Options.ApiAddress, Options.ApiEncryption, Options.ApiCertificate, "api", Options.ApiServerCert, Options.ApiServerKey));
        }

        return listeners;
    }

    private void AddRtsp(List<Listener> listeners)
    {
        if (!Options.RtspTransports.HasFlag(StreamServerTransports.Tcp))
            throw Fail("rtspTransports", "tcp cannot be left out: it is what works through every router.");
        if (Options.RtspEncryption is < StreamServerEncryption.No or > StreamServerEncryption.Optional) throw Fail("rtspEncryption", "This value is unknown.");
        if (Options.RtspEncryption != StreamServerEncryption.No)
        {
            listeners.Add(CreateListener(
                ListenerKind.Rtsps, "rtspsAddress", Options.RtspsAddress, true, Options.RtspCertificate, "rtsp", Options.RtspServerCert, Options.RtspServerKey));
        }

        if (Options.RtspEncryption == StreamServerEncryption.Strict) return;
        bool useUdp = Options.RtspTransports.HasFlag(StreamServerTransports.Udp);
        int udpPort = 0;
        if (useUdp)
        {
            IPEndPoint rtsp = ParseEndPoint("rtspAddress", Options.RtspAddress);
            IPEndPoint rtp = ParseEndPoint("rtpAddress", Options.RtpAddress);
            IPEndPoint rtcp = ParseEndPoint("rtcpAddress", Options.RtcpAddress);
            CheckSameNetwork("rtpAddress", rtp, rtsp);
            CheckSameNetwork("rtcpAddress", rtcp, rtsp);
            udpPort = rtp.Port;
            if (udpPort % 2 != 0) throw Fail("rtpAddress", "The port must be an even number.");
            if (rtcp.Port != (udpPort == 0 ? 0 : udpPort + 1)) throw Fail("rtcpAddress", "The port must be the one after the port of rtpAddress.");
        }

        listeners.Add(CreateListener(ListenerKind.Rtsp, "rtspAddress", Options.RtspAddress, false, null, "rtsp", null, null, useUdp, udpPort));
    }

    private void CheckSameNetwork(string name, IPEndPoint endPoint, IPEndPoint rtsp)
    {
        if (!endPoint.Address.Equals(ListenAddress.Everywhere) && !endPoint.Address.Equals(rtsp.Address))
            throw Fail(name, "The address before the colon must be left out, or be the one of rtspAddress.");
    }

    private Listener CreateListener(
        ListenerKind kind,
        string name,
        string address,
        bool isEncrypted,
        ServerCertificate certificate,
        string prefix,
        string certificatePath,
        string keyPath,
        bool useUdp = false,
        int udpPort = 0)
    {
        IPEndPoint endPoint = ParseEndPoint(name, address);
        string signature = string.Create(
            CultureInfo.InvariantCulture,
            $"{endPoint}|{isEncrypted}|{useUdp}|{udpPort}|{Options.RtspAuthMethods}|{Options.UdpMaxPayloadSize}|{Options.ReadTimeout}");
        if (isEncrypted)
        {
            signature += certificate == null ? $"|{certificatePath}|{keyPath}" : $"|{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(certificate)}";
            certificate ??= ReadCertificate(prefix, certificatePath, keyPath);
        }

        LiveServerOptions options = new LiveServerOptions
        {
            ListenAddress = endPoint.Address,
            Port = endPoint.Port,
            MaxViewers = MaxViewersPerPort,
            AllowUdp = useUdp,
            UdpPort = udpPort,
            Certificate = isEncrypted ? certificate : null,
            RtspLogin = Options.RtspAuthMethods,
            PublisherTimeout = Options.ReadTimeout,
            MaxPacketSize = Options.UdpMaxPayloadSize
        };
        return new Listener(kind, options, signature);
    }

    private ServerCertificate ReadCertificate(string prefix, string certificatePath, string keyPath)
    {
        if (string.IsNullOrEmpty(certificatePath)) throw Fail(prefix + "ServerCert", "Encryption needs a certificate.");
        if (string.IsNullOrEmpty(keyPath)) throw Fail(prefix + "ServerKey", "Encryption needs the certificate's private key.");
        try
        {
            return ServerCertificate.FromPemFiles(Resolve(certificatePath), Resolve(keyPath));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException or FormatException)
        {
            throw Fail(prefix + "ServerCert", $"The certificate {certificatePath} with the key {keyPath} cannot be used: {e.Message}");
        }
    }

    private string Resolve(string path) => Options.BaseFolder == null ? path : Path.Combine(Options.BaseFolder, path);

    private IPEndPoint ParseEndPoint(string name, string text) => ListenAddress.TryParse(text, out IPEndPoint endPoint)
        ? endPoint
        : throw Fail(name, "An address like :8554 (everywhere) or 127.0.0.1:8554 (only there) is expected here.");

    private StreamServerSettingsException FailPath(string path, string setting, string problem, string lineOf = null)
    {
        string name = "paths." + path + ".";
        foreach (string candidate in new[] { name + setting, name + lineOf, "pathDefaults." + setting, "paths." + path })
        {
            if (Options.Lines.TryGetValue(candidate, out int line)) return new StreamServerSettingsException(name + setting, problem, line);
        }

        return new StreamServerSettingsException(name + setting, problem);
    }

    private StreamServerSettingsException Fail(string name, string problem, string lineOf = null)
    {
        if (!Options.Lines.TryGetValue(name, out int line) && lineOf != null) Options.Lines.TryGetValue(lineOf, out line);
        return new StreamServerSettingsException(name, problem, line);
    }
}
