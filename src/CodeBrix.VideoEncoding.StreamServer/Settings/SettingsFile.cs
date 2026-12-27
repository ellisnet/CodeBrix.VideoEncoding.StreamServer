using System;
using System.Collections.Generic;

namespace CodeBrix.VideoEncoding.StreamServer.Settings;

/// <summary>Puts settings from a file, or from the control API, into options.</summary>
internal static class SettingsFile
{
    private static readonly Dictionary<string, string> OldServerNames = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["rtspDisable"] = "rtsp", ["protocols"] = "rtspTransports", ["encryption"] = "rtspEncryption", ["serverKey"] = "rtspServerKey",
        ["serverCert"] = "rtspServerCert", ["authMethods"] = "rtspAuthMethods", ["externalAuthenticationURL"] = "authHTTPAddress"
    };

    private static readonly Dictionary<string, string> OldPathNames = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["publishUser"] = "authInternalUsers", ["publishPass"] = "authInternalUsers", ["publishIPs"] = "authInternalUsers",
        ["readUser"] = "authInternalUsers", ["readPass"] = "authInternalUsers", ["readIPs"] = "authInternalUsers",
        ["disablePublisherOverride"] = "overridePublisher", ["sourceProtocol"] = "rtspTransport"
    };

    public static StreamServerOptions Read(string yaml, string baseFolder)
    {
        StreamServerOptions options = new StreamServerOptions { BaseFolder = baseFolder };
        List<string> warnings = new List<string>();
        SettingNode root = SettingNode.FromYaml(yaml);
        ReadServer(options, root, warnings, includePaths: true);
        options.SetWarnings(warnings);
        return options;
    }

    public static void ReadServer(StreamServerOptions options, SettingNode root, List<string> warnings, bool includePaths)
    {
        foreach (KeyValuePair<string, SettingNode> member in root.Members)
        {
            string name = member.Key;
            SettingNode node = member.Value;
            options.Lines[name] = node.Line;
            if (includePaths && name == "pathDefaults")
            {
                ReadPath(options, options.PathDefaults, node, name, warnings);
            }
            else if (includePaths && name == "paths")
            {
                ReadPaths(options, node, warnings);
            }
            else if (name == "rtspTrustedProxies")
            {
                if (!node.IsOff) throw SettingValues.Fail(node, name, "Proxies in front of RTSP are not possible here, and every client would seem to come from the proxy.");
            }
            else if (!TryRead(ServerSettingNames.All, options, node, name, name))
            {
                ThrowIfUnknown(SkippedFeature.OfServer, OldServerNames, ServerSettingNames.All, node, name, name);
            }

            if (name == "rtspTransports" && node.Items.Exists(item => item.Text == "multicast"))
                AddOnce(warnings, "RTSP over multicast is not available here; UDP and TCP are.");
        }

        AddNotices(SkippedFeature.OfServer, root, warnings);
    }

    public static void ReadPath(StreamServerOptions options, PathOptions path, SettingNode node, string fullName, List<string> warnings)
    {
        if (node.Kind == SettingNodeKind.Null) return;
        if (node.Kind != SettingNodeKind.Map) throw SettingValues.Fail(node, fullName, "Settings like \"source: publisher\" are expected here.");
        foreach (KeyValuePair<string, SettingNode> member in node.Members)
        {
            string memberName = fullName + "." + member.Key;
            options.Lines[memberName] = member.Value.Line;
            if (!TryRead(PathSettingNames.All, path, member.Value, member.Key, memberName))
                ThrowIfUnknown(SkippedFeature.OfPath, OldPathNames, PathSettingNames.All, member.Value, member.Key, memberName);
        }

        AddNotices(SkippedFeature.OfPath, node, warnings);
    }

    public static string Unknown(string name, IEnumerable<string> known)
    {
        string nearest = null;
        int best = 3;
        foreach (string candidate in known)
        {
            int distance = Distance(name, candidate);
            if (distance >= best) continue;
            best = distance;
            nearest = candidate;
        }

        return nearest == null ? $"\"{name}\" is not a known setting." : $"\"{name}\" is not a known setting. Is \"{nearest}\" meant?";
    }

    private static void ReadPaths(StreamServerOptions options, SettingNode node, List<string> warnings)
    {
        if (node.Kind == SettingNodeKind.Null) return;
        if (node.Kind != SettingNodeKind.Map) throw SettingValues.Fail(node, "paths", "Names of paths are expected here, each followed by a colon.");
        foreach (KeyValuePair<string, SettingNode> member in node.Members)
        {
            string fullName = "paths." + member.Key;
            options.Lines[fullName] = member.Value.Line;
            PathOptions path = new PathOptions();
            ReadPath(options, path, member.Value, fullName, warnings);
            options.Paths[member.Key] = path;
        }
    }

    private static bool TryRead<TOptions>(ISetting<TOptions>[] settings, TOptions options, SettingNode node, string name, string fullName)
    {
        foreach (ISetting<TOptions> setting in settings)
        {
            if (setting.Name != name) continue;
            setting.Read(options, node, fullName);
            return true;
        }

        return false;
    }

    private static void ThrowIfUnknown<TOptions>(
        SkippedFeature[] skipped,
        Dictionary<string, string> oldNames,
        ISetting<TOptions>[] settings,
        SettingNode node,
        string name,
        string fullName)
    {
        foreach (SkippedFeature feature in skipped)
        {
            if (feature.Contains(name)) return;
        }

        if (oldNames.TryGetValue(name, out string newName)) throw SettingValues.Fail(node, fullName, $"This is an old name. Use \"{newName}\" instead.");
        throw SettingValues.Fail(node, fullName, Unknown(name, Array.ConvertAll(settings, setting => setting.Name)));
    }

    private static void AddNotices(SkippedFeature[] skipped, SettingNode node, List<string> warnings)
    {
        foreach (SkippedFeature feature in skipped)
        {
            if (feature.IsWanted(node.Members)) AddOnce(warnings, feature.Notice);
        }
    }

    private static void AddOnce(List<string> warnings, string text)
    {
        if (!warnings.Contains(text)) warnings.Add(text);
    }

    // The number of letters to add, drop or change.
    private static int Distance(string a, string b)
    {
        int[] row = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) row[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            int diagonal = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = char.ToLowerInvariant(a[i - 1]) == char.ToLowerInvariant(b[j - 1]) ? 0 : 1;
                int value = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diagonal + cost);
                diagonal = row[j];
                row[j] = value;
            }
        }

        return row[b.Length];
    }
}
