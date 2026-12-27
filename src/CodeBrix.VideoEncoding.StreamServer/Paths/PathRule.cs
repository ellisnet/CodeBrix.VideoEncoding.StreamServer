using System.Text.RegularExpressions;

namespace CodeBrix.VideoEncoding.StreamServer.Paths;

/// <summary>The settings of a path, and the expression that finds the paths they are for.</summary>
internal sealed class PathRule
{
    public PathRule(PathSettings settings, Regex pattern)
    {
        Settings = settings;
        Pattern = pattern;
    }

    public PathSettings Settings { get; }

    /// <summary>Null for the settings of a single path.</summary>
    public Regex Pattern { get; }
}
