using System;

namespace CodeBrix.VideoEncoding.StreamServer.Paths;

/// <summary>The rules for names of paths.</summary>
internal static class PathName
{
    private const int MaxLength = 256;

    /// <summary>What is wrong with a name, or null when it is fine.</summary>
    public static string FindProblem(string name)
    {
        if (string.IsNullOrEmpty(name)) return "The name of a path cannot be empty.";
        if (name.Length > MaxLength) return "The name of the path is too long.";
        if (name[0] == '/' || name[^1] == '/') return "The name of a path cannot begin or end with a slash.";
        foreach (char c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '/' or '.'))
                return "The name of a path consists of letters (a to z), digits, underscores, hyphens, full stops and slashes.";
        }

        foreach (string part in name.Split('/'))
        {
            if (part is "" or "." or "..") return "The name of a path cannot have empty parts or parts like \"..\".";
        }

        return null;
    }
}
