using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;

namespace CodeBrix.VideoEncoding.StreamServer.Control;

/// <summary>Writes paths and connections as the control API shows them.</summary>
internal static class ApiObjects
{
    public static JsonObject FromPath(StreamServerPath path, IReadOnlyList<StreamServerViewer> viewers)
    {
        JsonArray tracks = new JsonArray();
        JsonArray codecs = new JsonArray();
        if (path.VideoCodecId != null)
        {
            string codec = path.VideoCodecId.ToUpperInvariant();
            codecs.Add(codec);
            tracks.Add(new JsonObject { ["codec"] = codec, ["codecProps"] = new JsonObject { ["width"] = path.Width, ["height"] = path.Height } });
        }

        if (path.HasAudio)
        {
            codecs.Add("Opus");
            tracks.Add(new JsonObject { ["codec"] = "Opus", ["codecProps"] = null });
        }

        JsonArray readers = new JsonArray();
        foreach (StreamServerViewer viewer in viewers) readers.Add(FromReader(viewer));
        string since = path.AvailableSince == null ? null : ToText(path.AvailableSince.Value);
        return new JsonObject
        {
            ["name"] = path.Name,
            ["confName"] = path.SettingsName,
            ["available"] = path.IsAvailable,
            ["availableTime"] = since,
            ["online"] = path.IsAvailable,
            ["onlineTime"] = since,
            ["recording"] = false,
            ["source"] = path.SourceKind == null ? null : new JsonObject { ["type"] = ToSourceType(path.SourceKind.Value), ["id"] = ToSourceId(path) },
            ["tracks2"] = tracks,
            ["readerCount"] = viewers.Count,
            ["inboundBytes"] = path.BytesReceived,
            ["outboundBytes"] = path.BytesSent,
            ["inboundFramesInError"] = 0,
            ["forwardDestCount"] = 0,
            ["ready"] = path.IsAvailable,
            ["readyTime"] = since,
            ["bytesReceived"] = path.BytesReceived,
            ["bytesSent"] = path.BytesSent,
            ["tracks"] = codecs,
            ["readers"] = readers
        };
    }

    public static JsonObject FromReader(StreamServerViewer viewer) => new JsonObject
    {
        ["type"] = viewer.Protocol switch { "rtsp" => "rtspSession", "rtsps" => "rtspsSession", _ => "webmSession" },
        ["id"] = viewer.Id.ToString()
    };

    /// <summary>The fetching of a stream from another server.</summary>
    public static JsonObject FromFetchedSource(StreamServerPath path) => new JsonObject
    {
        ["created"] = path.SourceKind == null ? null : ToText(path.SourceSince),
        ["state"] = path.IsAvailable ? "running" : path.LastError != null ? "error" : path.IsSourceExpected ? "running" : "idle",
        ["lastError"] = path.LastError ?? string.Empty,
        ["type"] = "rtspSource",
        ["typeSpecific"] = path.SourceKind == null
            ? null
            : new JsonObject
            {
                ["remoteAddr"] = ToText(path.SourceEndPoint),
                ["transport"] = path.IsSourceUdp ? "UDP" : "TCP",
                ["inboundBytes"] = path.BytesReceived,
                ["inboundRTPPacketsLost"] = path.PacketsLost
            }
    };

    /// <summary>A publisher as an RTSP session.</summary>
    public static JsonObject ToSession(StreamServerPath path) => ToSession(
        path.SourceId, path.SourceSince, path.SourceEndPoint, "publish", path.Name, path.PublisherQuery, path.PublisherName, null, path.PublisherAgent,
        path.IsSourceUdp ? "UDP" : "TCP", path.BytesReceived, 0, path.PacketsLost);

    /// <summary>A viewer as an RTSP session.</summary>
    public static JsonObject ToSession(StreamServerViewer viewer) => ToSession(
        viewer.Id, viewer.ConnectedAt, viewer.RemoteEndPoint, "read", viewer.Path, viewer.Query, viewer.UserName, viewer.ExpiresAt, viewer.UserAgent, null, 0, viewer.BytesSent, 0);

    /// <summary>The connection of a session. Each session has exactly one here, so both have the same id.</summary>
    public static JsonObject ToConnection(JsonObject session) => new JsonObject
    {
        ["id"] = session["id"].DeepClone(),
        ["created"] = session["created"].DeepClone(),
        ["remoteAddr"] = session["remoteAddr"].DeepClone(),
        ["session"] = session["id"].DeepClone(),
        ["tunnel"] = "none",
        ["inboundBytes"] = session["inboundBytes"].DeepClone(),
        ["outboundBytes"] = session["outboundBytes"].DeepClone(),
        ["bytesReceived"] = session["inboundBytes"].DeepClone(),
        ["bytesSent"] = session["outboundBytes"].DeepClone()
    };

    public static string ToText(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private static JsonObject ToSession(
        Guid id,
        DateTimeOffset created,
        IPEndPoint address,
        string state,
        string path,
        string query,
        string user,
        DateTimeOffset? expiresAt,
        string userAgent,
        string transport,
        long received,
        long sent,
        long lost) => new JsonObject
    {
        ["id"] = id.ToString(),
        ["created"] = ToText(created),
        ["remoteAddr"] = ToText(address),
        ["state"] = state,
        ["path"] = path,
        ["query"] = WithoutToken(query),
        ["user"] = user,
        ["expiresAt"] = expiresAt == null ? null : ToText(expiresAt.Value),
        ["userAgent"] = userAgent,
        ["transportProtocol"] = transport,
        ["conns"] = new JsonArray(id.ToString()),
        ["inboundBytes"] = received,
        ["inboundRTPPacketsLost"] = lost,
        ["outboundBytes"] = sent,
        ["bytesReceived"] = received,
        ["bytesSent"] = sent
    };

    // Whoever may use the API must not be able to act as somebody else with what it shows.
    private static string WithoutToken(string query)
    {
        string[] pairs = query.Split('&');
        for (int i = 0; i < pairs.Length; i++)
        {
            int equals = pairs[i].IndexOf('=');
            if (equals > 0 && (Uri.UnescapeDataString(pairs[i].AsSpan(0, equals)) is "token" or "jwt" or "pass" or "password")) pairs[i] = pairs[i].Substring(0, equals + 1) + "...";
        }

        return string.Join('&', pairs);
    }

    private static string ToText(IPEndPoint address)
    {
        if (address == null) return string.Empty;
        return (address.Address.IsIPv4MappedToIPv6 ? new IPEndPoint(address.Address.MapToIPv4(), address.Port) : address).ToString();
    }

    private static string ToSourceId(StreamServerPath path) =>
        path.SourceKind is StreamSourceKind.Publisher or StreamSourceKind.SecurePublisher ? path.SourceId.ToString() : string.Empty;

    private static string ToSourceType(StreamSourceKind kind) => kind switch
    {
        StreamSourceKind.Publisher => "rtspSession",
        StreamSourceKind.SecurePublisher => "rtspsSession",
        StreamSourceKind.Fetched => "rtspSource",
        _ => "application"
    };
}
