using System.Text.Json.Nodes;

namespace CodeBrix.VideoEncoding.StreamServer.Settings;

/// <summary>
/// One named setting of an options object. The settings file, the control API and the copying of options all go through it, so
/// that none of them can forget one.
/// </summary>
internal interface ISetting<TOptions>
{
    string Name { get; }

    /// <summary>Puts a value from a file or from the API into the options.</summary>
    void Read(TOptions options, SettingNode node, string fullName);

    /// <summary>The value for the API, with secrets hidden.</summary>
    JsonNode Write(TOptions options);

    void Copy(TOptions from, TOptions to);

    /// <summary>Whether there is a value, as opposed to null.</summary>
    bool IsSet(TOptions options);
}
