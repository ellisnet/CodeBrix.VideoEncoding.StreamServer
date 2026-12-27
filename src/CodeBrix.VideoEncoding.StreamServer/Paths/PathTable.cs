using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace CodeBrix.VideoEncoding.StreamServer.Paths;

/// <summary>All paths of the settings.</summary>
internal sealed class PathTable
{
    private readonly Dictionary<string, PathSettings> single = new Dictionary<string, PathSettings>(StringComparer.Ordinal);
    private readonly List<PathRule> patterns = new List<PathRule>();

    public PathTable(IEnumerable<PathRule> rules)
    {
        foreach (PathRule rule in rules)
        {
            if (rule.Pattern == null) single[rule.Settings.Name] = rule.Settings;
            else patterns.Add(rule);
        }

        patterns.Sort((a, b) =>
        {
            int order = IsForAll(a).CompareTo(IsForAll(b));
            return order != 0 ? order : string.CompareOrdinal(a.Settings.Name, b.Settings.Name);
        });
    }

    /// <summary>The paths with a name of their own.</summary>
    public IReadOnlyDictionary<string, PathSettings> Single => single;

    /// <summary>The settings for a path, or null when it is not meant to exist.</summary>
    public PathMatch Find(string name)
    {
        if (single.TryGetValue(name, out PathSettings settings)) return new PathMatch(settings, [name]);
        if (PathName.FindProblem(name) != null) return null;
        foreach (PathRule rule in patterns)
        {
            Match match = rule.Pattern.Match(name);
            if (!match.Success) continue;
            string[] groups = new string[match.Groups.Count];
            for (int i = 0; i < groups.Length; i++) groups[i] = match.Groups[i].Value;
            return new PathMatch(rule.Settings, groups);
        }

        return null;
    }

    private static bool IsForAll(PathRule rule) => rule.Settings.Name is "all" or "all_others";
}
