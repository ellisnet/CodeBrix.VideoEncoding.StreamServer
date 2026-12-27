using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using CodeBrix.VideoEncoding.Streaming.Core;

namespace CodeBrix.VideoEncoding.StreamServer.Settings;

/// <summary>Reads and writes the kinds of values that settings have.</summary>
internal static class SettingValues
{
    /// <summary>What the API shows instead of a secret.</summary>
    public const string Hidden = "********";

    private static readonly (string Name, double Ticks)[] Units =
    [
        ("d", TimeSpan.TicksPerDay), ("h", TimeSpan.TicksPerHour), ("ms", TimeSpan.TicksPerMillisecond), ("m", TimeSpan.TicksPerMinute),
        ("ns", 0.01), ("us", TimeSpan.TicksPerMicrosecond), ("µs", TimeSpan.TicksPerMicrosecond), ("s", TimeSpan.TicksPerSecond)
    ];

    public static StreamServerSettingsException Fail(SettingNode node, string name, string problem) =>
        new StreamServerSettingsException(name, problem, node.Line);

    public static string ReadText(SettingNode node, string name)
    {
        if (node.Kind == SettingNodeKind.Null) return null;
        if (node.Kind != SettingNodeKind.Text) throw Fail(node, name, "One value is expected here.");
        return node.Text.Length == 0 ? null : node.Text;
    }

    public static string ReadSecret(SettingNode node, string name)
    {
        string text = ReadText(node, name);
        if (text != null && text.Contains(Hidden, StringComparison.Ordinal)) throw Fail(node, name, "This is only the stand-in for a hidden password. Send the real one.");
        return text;
    }

    public static JsonNode WriteText(string value) => JsonValue.Create(value ?? string.Empty);

    public static JsonNode WriteSecret(string value) => JsonValue.Create(string.IsNullOrEmpty(value) ? string.Empty : Hidden);

    /// <summary>An address, without the password that may stand in it.</summary>
    public static JsonNode WriteAddress(string value)
    {
        if (string.IsNullOrEmpty(value)) return WriteText(value);
        int scheme = value.IndexOf("://", StringComparison.Ordinal);
        if (scheme < 0) return WriteText(value);
        int start = scheme + 3;
        int end = value.IndexOfAny(['/', '?'], start);
        int at = value.LastIndexOf('@', end < 0 ? value.Length - 1 : end);
        int colon = at < 0 ? -1 : value.IndexOf(':', start);
        string shown = colon >= 0 && colon < at ? value.Substring(0, colon + 1) + Hidden + value.Substring(at) : value;
        int query = shown.IndexOf('?');
        return WriteText(query < 0 || shown.EndsWith("?$MTX_QUERY", StringComparison.Ordinal) ? shown : shown.Substring(0, query + 1) + Hidden);
    }

    public static bool ReadSwitch(SettingNode node, string name)
    {
        switch (node.Kind == SettingNodeKind.Text ? node.Text : null)
        {
            case "true" or "yes": return true;
            case "false" or "no": return false;
            default: throw Fail(node, name, "true or false is expected here.");
        }
    }

    public static bool? ReadOptionalSwitch(SettingNode node, string name) => node.Kind == SettingNodeKind.Null ? null : ReadSwitch(node, name);

    public static int ReadNumber(SettingNode node, string name)
    {
        if (node.Kind == SettingNodeKind.Text && int.TryParse(node.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value) && value >= 0)
            return value;
        throw Fail(node, name, "A whole number, 0 or more, is expected here.");
    }

    public static int? ReadOptionalNumber(SettingNode node, string name) => node.Kind == SettingNodeKind.Null ? null : ReadNumber(node, name);

    public static TimeSpan ReadDuration(SettingNode node, string name)
    {
        string text = node.Kind == SettingNodeKind.Text ? node.Text : string.Empty;
        if (node.Kind is SettingNodeKind.List or SettingNodeKind.Map || !TryParseDuration(text, out TimeSpan value))
            throw Fail(node, name, "A length of time is expected here, like 10s, 500ms, 2m30s or 1d.");
        return value;
    }

    public static TimeSpan? ReadOptionalDuration(SettingNode node, string name) => node.Kind == SettingNodeKind.Null ? null : ReadDuration(node, name);

    public static bool TryParseDuration(string text, out TimeSpan value)
    {
        value = TimeSpan.Zero;
        if (text.Length == 0 || text == "0") return true;
        double ticks = 0;
        int position = 0;
        while (position < text.Length)
        {
            int digits = position;
            while (position < text.Length && (char.IsAsciiDigit(text[position]) || text[position] == '.')) position++;
            if (!double.TryParse(text.AsSpan(digits, position - digits), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double number)) return false;
            int unit = position;
            while (position < text.Length && !char.IsAsciiDigit(text[position]) && text[position] != '.') position++;
            string found = text.Substring(unit, position - unit);
            int index = Array.FindIndex(Units, known => known.Name == found);
            if (index < 0) return false;
            ticks += number * Units[index].Ticks;
        }

        // Timers take no more than about 49 days, and nothing here is that slow.
        if (ticks > 30 * (double)TimeSpan.TicksPerDay) return false;
        value = new TimeSpan((long)Math.Round(ticks));
        return true;
    }

    public static string FormatDuration(TimeSpan value)
    {
        if (value == TimeSpan.Zero) return "0s";
        StringBuilder text = new StringBuilder();
        if (value.Days != 0) text.Append(value.Days).Append('d');
        if (value.Hours != 0) text.Append(value.Hours).Append('h');
        if (value.Minutes != 0) text.Append(value.Minutes).Append('m');
        double seconds = (value.Ticks % TimeSpan.TicksPerMinute) / (double)TimeSpan.TicksPerSecond;
        if (seconds >= 1) text.Append(seconds.ToString("0.#######", CultureInfo.InvariantCulture)).Append('s');
        else if (seconds > 0) text.Append((seconds * 1000).ToString("0.####", CultureInfo.InvariantCulture)).Append("ms");
        return text.ToString();
    }

    public static List<TItem> ReadList<TItem>(SettingNode node, string name, Func<SettingNode, string, TItem> read)
    {
        List<TItem> items = new List<TItem>();
        if (node.Kind == SettingNodeKind.Null) return items;
        if (node.Kind != SettingNodeKind.List) throw Fail(node, name, "A list is expected here, like [a, b].");
        for (int i = 0; i < node.Items.Count; i++)
        {
            items.Add(read(node.Items[i], string.Create(CultureInfo.InvariantCulture, $"{name}[{i + 1}]")));
        }

        return items;
    }

    public static JsonNode WriteList<TItem>(IEnumerable<TItem> items, Func<TItem, JsonNode> write)
    {
        JsonArray list = new JsonArray();
        foreach (TItem item in items) list.Add(write(item));
        return list;
    }

    public static string ReadItem(SettingNode node, string name) => ReadText(node, name) ?? throw Fail(node, name, "This entry is empty.");

    public static StreamServerAction ReadAction(SettingNode node, string name) =>
        TryParseAction(ReadText(node, name), out StreamServerAction action)
            ? action
            : throw Fail(node, name, "publish, read, playback, api, metrics, pprof or ui is expected here.");

    public static bool TryParseAction(string text, out StreamServerAction action)
    {
        foreach (StreamServerAction known in Enum.GetValues<StreamServerAction>())
        {
            if (ToText(known) != text) continue;
            action = known;
            return true;
        }

        action = default;
        return false;
    }

    public static string ToText(StreamServerAction action) => action switch
    {
        StreamServerAction.Publish => "publish",
        StreamServerAction.Read => "read",
        StreamServerAction.Playback => "playback",
        StreamServerAction.Api => "api",
        StreamServerAction.Metrics => "metrics",
        StreamServerAction.Pprof => "pprof",
        _ => "ui"
    };

    public static StreamPermission ReadPermission(SettingNode node, string name)
    {
        Members members = new Members(node, name, "action", "path");
        SettingNode action = members["action"] ?? throw Fail(node, name, "The action is missing.");
        return new StreamPermission(ReadAction(action, name + ".action"), members["path"] == null ? null : ReadText(members["path"], name + ".path"));
    }

    public static JsonNode WritePermission(StreamPermission permission) =>
        new JsonObject { ["action"] = ToText(permission.Action), ["path"] = permission.Path };

    public static StreamServerUser ReadUser(SettingNode node, string name)
    {
        Members members = new Members(node, name, "user", "pass", "ips", "permissions");
        StreamServerUser user = new StreamServerUser();
        ReadUser(user, members, name);
        if (user.User == null) throw Fail(node, name, "The user name is missing. Write \"user: any\" when everybody is meant.");
        return user;
    }

    /// <summary>Changes only what is given.</summary>
    public static void ReadUser(StreamServerUser user, Members members, string name)
    {
        if (members["user"] != null) user.User = ReadText(members["user"], name + ".user");
        if (members["pass"] != null) user.Pass = ReadSecret(members["pass"], name + ".pass");
        if (members["ips"] != null)
        {
            user.Ips.Clear();
            foreach (string ip in ReadList(members["ips"], name + ".ips", ReadItem)) user.Ips.Add(ip);
        }

        if (members["permissions"] == null) return;
        user.Permissions.Clear();
        foreach (StreamPermission permission in ReadList(members["permissions"], name + ".permissions", ReadPermission)) user.Permissions.Add(permission);
    }

    public static JsonNode WriteUser(StreamServerUser user) => new JsonObject
    {
        ["user"] = user.User ?? string.Empty,
        ["pass"] = WriteSecret(user.Pass),
        ["ips"] = WriteList(user.Ips, WriteText),
        ["permissions"] = WriteList(user.Permissions, WritePermission)
    };

    public static StreamServerAuthMethod ReadAuthMethod(SettingNode node, string name) => ReadText(node, name) switch
    {
        "internal" => StreamServerAuthMethod.Internal,
        "http" => StreamServerAuthMethod.Http,
        "jwt" => StreamServerAuthMethod.Jwt,
        "application" => StreamServerAuthMethod.Application,
        _ => throw Fail(node, name, "internal, http, jwt or application is expected here.")
    };

    public static JsonNode WriteAuthMethod(StreamServerAuthMethod value) => JsonValue.Create(value.ToString().ToLowerInvariant());

    public static StreamServerEncryption ReadEncryption(SettingNode node, string name) => ReadText(node, name) switch
    {
        "no" or "false" => StreamServerEncryption.No,
        "strict" or "yes" or "true" => StreamServerEncryption.Strict,
        "optional" => StreamServerEncryption.Optional,
        _ => throw Fail(node, name, "\"no\", \"strict\" or \"optional\" is expected here.")
    };

    public static JsonNode WriteEncryption(StreamServerEncryption value) => JsonValue.Create(value.ToString().ToLowerInvariant());

    public static StreamServerTransports ReadTransports(SettingNode node, string name)
    {
        StreamServerTransports transports = 0;
        foreach (string text in ReadList(node, name, ReadItem))
        {
            transports |= text switch
            {
                "tcp" => StreamServerTransports.Tcp,
                "udp" => StreamServerTransports.Udp,
                "multicast" => 0,
                _ => throw Fail(node, name, "udp and tcp are expected here.")
            };
        }

        return transports == 0 ? throw Fail(node, name, "At least one of udp and tcp is needed.") : transports;
    }

    public static JsonNode WriteTransports(StreamServerTransports value)
    {
        JsonArray list = new JsonArray();
        if (value.HasFlag(StreamServerTransports.Udp)) list.Add("udp");
        if (value.HasFlag(StreamServerTransports.Tcp)) list.Add("tcp");
        return list;
    }

    public static RtspLoginMethods ReadLoginMethods(SettingNode node, string name)
    {
        RtspLoginMethods methods = 0;
        foreach (string text in ReadList(node, name, ReadItem))
        {
            methods |= text switch
            {
                "basic" => RtspLoginMethods.Basic,
                "digest" => RtspLoginMethods.Digest,
                _ => throw Fail(node, name, "basic and digest are expected here.")
            };
        }

        return methods == 0 ? throw Fail(node, name, "At least one of basic and digest is needed.") : methods;
    }

    public static JsonNode WriteLoginMethods(RtspLoginMethods value)
    {
        JsonArray list = new JsonArray();
        if (value.HasFlag(RtspLoginMethods.Basic)) list.Add("basic");
        if (value.HasFlag(RtspLoginMethods.Digest)) list.Add("digest");
        return list;
    }

    public static bool? ReadSourceTransport(SettingNode node, string name) => ReadText(node, name) switch
    {
        null => null,
        "automatic" or "tcp" => false,
        "udp" => true,
        _ => throw Fail(node, name, "automatic, tcp or udp is expected here.")
    };

    public static JsonNode WriteSourceTransport(bool? value) => JsonValue.Create(value == true ? "udp" : "tcp");
}
