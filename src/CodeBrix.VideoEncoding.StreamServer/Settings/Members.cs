using System;
using System.Collections.Generic;

namespace CodeBrix.VideoEncoding.StreamServer.Settings;

/// <summary>The members of a small object in the settings, where only certain names are allowed.</summary>
internal sealed class Members
{
    private readonly Dictionary<string, SettingNode> found = new Dictionary<string, SettingNode>(StringComparer.Ordinal);

    public Members(SettingNode node, string name, params string[] allowed)
    {
        if (node.Kind != SettingNodeKind.Map) throw SettingValues.Fail(node, name, $"An entry with {string.Join(", ", allowed)} is expected here.");
        foreach (KeyValuePair<string, SettingNode> member in node.Members)
        {
            if (Array.IndexOf(allowed, member.Key) < 0)
                throw SettingValues.Fail(member.Value, name, SettingsFile.Unknown(member.Key, allowed));
            found[member.Key] = member.Value;
        }
    }

    public SettingNode this[string name] => found.TryGetValue(name, out SettingNode node) ? node : null;
}
