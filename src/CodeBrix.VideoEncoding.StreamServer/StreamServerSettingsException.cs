using System;

namespace CodeBrix.VideoEncoding.StreamServer;

/// <summary>A setting cannot be used. The message says which one, where, and why.</summary>
public sealed class StreamServerSettingsException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="setting">The setting's name as in a settings file, for example <c>paths.cam.source</c>.</param>
    /// <param name="problem">What is wrong with it.</param>
    /// <param name="line">The line in the settings file, or 0 when it did not come from one.</param>
    /// <param name="innerException">The cause, or null.</param>
    public StreamServerSettingsException(string setting, string problem, int line = 0, Exception innerException = null)
        : base(ToMessage(setting, problem, line), innerException)
    {
        Setting = setting ?? string.Empty;
        Problem = problem;
        Line = line;
    }

    /// <summary>The setting's name; empty when the whole file is meant.</summary>
    public string Setting { get; }

    /// <summary>What is wrong, without name and line.</summary>
    public string Problem { get; }

    /// <summary>The line in the settings file, counted from 1, or 0.</summary>
    public int Line { get; }

    private static string ToMessage(string setting, string problem, int line)
    {
        string text = string.IsNullOrEmpty(setting) ? problem : $"{setting}: {problem}";
        return line > 0 ? $"Line {line}: {text}" : text;
    }
}
