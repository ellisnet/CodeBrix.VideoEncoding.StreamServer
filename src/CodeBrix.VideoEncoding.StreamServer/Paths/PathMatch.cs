using System;
using System.Collections.Generic;
using System.Globalization;

namespace CodeBrix.VideoEncoding.StreamServer.Paths;

/// <summary>The settings that were found for a path.</summary>
internal sealed class PathMatch
{
    private const string QueryPlaceholder = "$MTX_QUERY";

    public PathMatch(PathSettings settings, IReadOnlyList<string> groups)
    {
        Settings = settings;
        Groups = groups;
    }

    public PathSettings Settings { get; }

    /// <summary>What the groups of the expression matched; the whole path comes first.</summary>
    public IReadOnlyList<string> Groups { get; }

    /// <summary>Puts the groups and the viewer's query into an address.</summary>
    public string Fill(string address, string query)
    {
        // The highest number first: $G1 is also the beginning of $G10.
        for (int i = Groups.Count - 1; i > 0; i--)
        {
            address = address.Replace("$G" + i.ToString(CultureInfo.InvariantCulture), Groups[i], StringComparison.Ordinal);
        }

        return address.Replace(QueryPlaceholder, IsPlain(query) ? query : string.Empty, StringComparison.Ordinal);
    }

    // It becomes part of a request to another server.
    private static bool IsPlain(string query)
    {
        foreach (char c in query)
        {
            if (c <= ' ' || c > '~') return false;
        }

        return true;
    }
}
