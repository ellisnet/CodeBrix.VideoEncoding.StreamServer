using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace CodeBrix.VideoEncoding.StreamServer.Access;

/// <summary>A <see cref="StreamPermission" />, ready to be checked.</summary>
internal sealed class PermissionRule
{
    private readonly StreamServerAction action;
    private readonly string path;
    private readonly Regex pattern;

    /// <exception cref="FormatException">The path is a regular expression that cannot be used.</exception>
    public PermissionRule(StreamPermission permission)
    {
        action = permission.Action;
        path = permission.Path;
        if (path.StartsWith('~')) pattern = PathPattern.Compile(path.Substring(1));
    }

    public static bool Allow(IReadOnlyList<PermissionRule> rules, StreamServerAction action, string path)
    {
        foreach (PermissionRule rule in rules)
        {
            if (rule.Allows(action, path)) return true;
        }

        return false;
    }

    private bool Allows(StreamServerAction wanted, string wantedPath)
    {
        if (wanted != action) return false;
        if (path.Length == 0 || action is not (StreamServerAction.Publish or StreamServerAction.Read or StreamServerAction.Playback)) return true;
        return pattern == null ? path == wantedPath : pattern.IsMatch(wantedPath);
    }
}
