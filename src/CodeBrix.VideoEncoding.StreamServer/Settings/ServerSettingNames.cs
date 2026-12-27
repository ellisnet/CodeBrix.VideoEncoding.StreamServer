using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using Options = CodeBrix.VideoEncoding.StreamServer.StreamServerOptions;

namespace CodeBrix.VideoEncoding.StreamServer.Settings;

/// <summary>Every setting of <see cref="StreamServerOptions" /> that has a name in a settings file, paths aside.</summary>
internal static class ServerSettingNames
{
    public static readonly ISetting<Options>[] All =
    [
        Duration("readTimeout", o => o.ReadTimeout, (o, v) => o.ReadTimeout = v),
        Duration("writeTimeout", o => o.WriteTimeout, (o, v) => o.WriteTimeout = v),
        Number("udpMaxPayloadSize", o => o.UdpMaxPayloadSize, (o, v) => o.UdpMaxPayloadSize = v),
        Number("maxViewers", o => o.MaxViewers, (o, v) => o.MaxViewers = v),
        Duration("holdViewers", o => o.HoldViewers, (o, v) => o.HoldViewers = v),

        new Setting<Options, StreamServerAuthMethod>("authMethod", o => o.AuthMethod, (o, v) => o.AuthMethod = v, SettingValues.ReadAuthMethod, SettingValues.WriteAuthMethod),
        new ListSetting<Options, StreamServerUser>("authInternalUsers", o => o.AuthInternalUsers, SettingValues.ReadUser, SettingValues.WriteUser, user => user.Copy()),
        Address("authHTTPAddress", o => o.AuthHttpAddress, (o, v) => o.AuthHttpAddress = v),
        Text("authHTTPFingerprint", o => o.AuthHttpFingerprint, (o, v) => o.AuthHttpFingerprint = v),
        Permissions("authHTTPExclude", o => o.AuthHttpExclude),
        Address("authJWTJWKS", o => o.AuthJwtJwks, (o, v) => o.AuthJwtJwks = v),
        Text("authJWTJWKSFingerprint", o => o.AuthJwtJwksFingerprint, (o, v) => o.AuthJwtJwksFingerprint = v),
        Address("authJWTOpenIDConfiguration", o => o.AuthJwtOpenIdConfiguration, (o, v) => o.AuthJwtOpenIdConfiguration = v),
        List("authJWTPublicKeys", o => o.AuthJwtPublicKeys),
        Text("authJWTClaimKey", o => o.AuthJwtClaimKey, (o, v) => o.AuthJwtClaimKey = v),
        Permissions("authJWTExclude", o => o.AuthJwtExclude),
        Text("authJWTIssuer", o => o.AuthJwtIssuer, (o, v) => o.AuthJwtIssuer = v),
        Text("authJWTAudience", o => o.AuthJwtAudience, (o, v) => o.AuthJwtAudience = v),
        Switch("authJWTInHTTPQuery", o => o.AuthJwtInHttpQuery, (o, v) => o.AuthJwtInHttpQuery = v),
        new Setting<Options, IDictionary<string, IList<string>>>("authJWTRequiredClaims", o => o.AuthJwtRequiredClaims, SetClaims, ReadClaims, WriteClaims),
        Permissions("authJWTDefaultPermissions", o => o.AuthJwtDefaultPermissions),
        Switch("authDisconnectOnExpiry", o => o.AuthDisconnectOnExpiry, (o, v) => o.AuthDisconnectOnExpiry = v),
        List("viewingLinkPublicKeys", o => o.ViewingLinkPublicKeys),

        Switch("api", o => o.Api, (o, v) => o.Api = v),
        Text("apiAddress", o => o.ApiAddress, (o, v) => o.ApiAddress = v),
        Switch("apiEncryption", o => o.ApiEncryption, (o, v) => o.ApiEncryption = v),
        Text("apiServerKey", o => o.ApiServerKey, (o, v) => o.ApiServerKey = v),
        Text("apiServerCert", o => o.ApiServerCert, (o, v) => o.ApiServerCert = v),
        List("apiTrustedProxies", o => o.ApiTrustedProxies),

        Switch("rtsp", o => o.Rtsp, (o, v) => o.Rtsp = v),
        new Setting<Options, StreamServerTransports>("rtspTransports", o => o.RtspTransports, (o, v) => o.RtspTransports = v, SettingValues.ReadTransports, SettingValues.WriteTransports),
        new Setting<Options, StreamServerEncryption>("rtspEncryption", o => o.RtspEncryption, (o, v) => o.RtspEncryption = v, SettingValues.ReadEncryption, SettingValues.WriteEncryption),
        Text("rtspAddress", o => o.RtspAddress, (o, v) => o.RtspAddress = v),
        Text("rtspsAddress", o => o.RtspsAddress, (o, v) => o.RtspsAddress = v),
        Text("rtpAddress", o => o.RtpAddress, (o, v) => o.RtpAddress = v),
        Text("rtcpAddress", o => o.RtcpAddress, (o, v) => o.RtcpAddress = v),
        Text("rtspServerKey", o => o.RtspServerKey, (o, v) => o.RtspServerKey = v),
        Text("rtspServerCert", o => o.RtspServerCert, (o, v) => o.RtspServerCert = v),
        new Setting<Options, Streaming.Core.RtspLoginMethods>("rtspAuthMethods", o => o.RtspAuthMethods, (o, v) => o.RtspAuthMethods = v, SettingValues.ReadLoginMethods, SettingValues.WriteLoginMethods),

        Switch("webm", o => o.Webm, (o, v) => o.Webm = v),
        Text("webmAddress", o => o.WebmAddress, (o, v) => o.WebmAddress = v),
        Switch("webmEncryption", o => o.WebmEncryption, (o, v) => o.WebmEncryption = v),
        Text("webmServerKey", o => o.WebmServerKey, (o, v) => o.WebmServerKey = v),
        Text("webmServerCert", o => o.WebmServerCert, (o, v) => o.WebmServerCert = v),
        List("webmTrustedProxies", o => o.WebmTrustedProxies),

        Text("publicHost", o => o.PublicHost, (o, v) => o.PublicHost = v),
        Text("publicHTTPAddress", o => o.PublicHttpAddress, (o, v) => o.PublicHttpAddress = v)
    ];

    private static ISetting<Options> Text(string name, Func<Options, string> get, Action<Options, string> set) =>
        new Setting<Options, string>(name, get, set, SettingValues.ReadText, SettingValues.WriteText);

    private static ISetting<Options> Address(string name, Func<Options, string> get, Action<Options, string> set) =>
        new Setting<Options, string>(name, get, set, SettingValues.ReadSecret, SettingValues.WriteAddress);

    private static ISetting<Options> Switch(string name, Func<Options, bool> get, Action<Options, bool> set) =>
        new Setting<Options, bool>(name, get, set, SettingValues.ReadSwitch, value => JsonValue.Create(value));

    private static ISetting<Options> Number(string name, Func<Options, int> get, Action<Options, int> set) =>
        new Setting<Options, int>(name, get, set, SettingValues.ReadNumber, value => JsonValue.Create(value));

    private static ISetting<Options> Duration(string name, Func<Options, TimeSpan> get, Action<Options, TimeSpan> set) =>
        new Setting<Options, TimeSpan>(name, get, set, SettingValues.ReadDuration, value => JsonValue.Create(SettingValues.FormatDuration(value)));

    private static ISetting<Options> List(string name, Func<Options, IList<string>> get) =>
        new ListSetting<Options, string>(name, get, SettingValues.ReadItem, SettingValues.WriteText);

    private static ISetting<Options> Permissions(string name, Func<Options, IList<StreamPermission>> get) =>
        new ListSetting<Options, StreamPermission>(name, get, SettingValues.ReadPermission, SettingValues.WritePermission);

    private static void SetClaims(Options options, IDictionary<string, IList<string>> claims)
    {
        options.AuthJwtRequiredClaims.Clear();
        foreach (KeyValuePair<string, IList<string>> claim in claims) options.AuthJwtRequiredClaims[claim.Key] = new List<string>(claim.Value);
    }

    private static IDictionary<string, IList<string>> ReadClaims(SettingNode node, string name)
    {
        Dictionary<string, IList<string>> claims = new Dictionary<string, IList<string>>(StringComparer.Ordinal);
        if (node.Kind == SettingNodeKind.Null) return claims;
        if (node.Kind != SettingNodeKind.Map) throw SettingValues.Fail(node, name, "Claims are expected here, like \"group: [viewers]\".");
        foreach (KeyValuePair<string, SettingNode> member in node.Members)
        {
            string fullName = name + "." + member.Key;
            claims[member.Key] = member.Value.Kind == SettingNodeKind.List
                ? SettingValues.ReadList(member.Value, fullName, SettingValues.ReadItem)
                : [SettingValues.ReadItem(member.Value, fullName)];
        }

        return claims;
    }

    private static JsonNode WriteClaims(IDictionary<string, IList<string>> claims)
    {
        JsonObject result = new JsonObject();
        foreach (KeyValuePair<string, IList<string>> claim in claims) result[claim.Key] = SettingValues.WriteList(claim.Value, SettingValues.WriteText);
        return result;
    }
}
