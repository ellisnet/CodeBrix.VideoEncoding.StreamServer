using System;
using System.Text.RegularExpressions;

namespace CodeBrix.VideoEncoding.StreamServer.Access;

/// <summary>Regular expressions for paths.</summary>
internal static class PathPattern
{
    /// <summary>
    /// Compiles an expression. It works in a time proportional to the length of the path, whatever a client sends.
    /// </summary>
    /// <exception cref="FormatException">The expression cannot be used.</exception>
    public static Regex Compile(string expression)
    {
        try
        {
            return new Regex(expression.Replace("(?P<", "(?<", StringComparison.Ordinal), RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException)
        {
            throw new FormatException("This regular expression cannot be used: " + e.Message, e);
        }
    }
}
