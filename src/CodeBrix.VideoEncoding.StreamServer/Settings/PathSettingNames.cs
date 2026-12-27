using System;
using System.Text.Json.Nodes;

namespace CodeBrix.VideoEncoding.StreamServer.Settings;

/// <summary>Every setting of <see cref="PathOptions" />.</summary>
internal static class PathSettingNames
{
    public static readonly ISetting<PathOptions>[] All =
    [
        Address("source", o => o.Source, (o, v) => o.Source = v),
        new Setting<PathOptions, string>("sourceFingerprint", o => o.SourceFingerprint, (o, v) => o.SourceFingerprint = v, SettingValues.ReadText, SettingValues.WriteText),
        Switch("sourceOnDemand", o => o.SourceOnDemand, (o, v) => o.SourceOnDemand = v),
        Duration("sourceOnDemandStartTimeout", o => o.SourceOnDemandStartTimeout, (o, v) => o.SourceOnDemandStartTimeout = v),
        Duration("sourceOnDemandCloseAfter", o => o.SourceOnDemandCloseAfter, (o, v) => o.SourceOnDemandCloseAfter = v),
        new Setting<PathOptions, int?>("maxReaders", o => o.MaxReaders, (o, v) => o.MaxReaders = v, SettingValues.ReadOptionalNumber, value => JsonValue.Create(value)),
        Switch("overridePublisher", o => o.OverridePublisher, (o, v) => o.OverridePublisher = v),
        new Setting<PathOptions, bool?>("rtspTransport", o => o.SourceOverUdp, (o, v) => o.SourceOverUdp = v, SettingValues.ReadSourceTransport, SettingValues.WriteSourceTransport),
        Address("sourceRedirect", o => o.SourceRedirect, (o, v) => o.SourceRedirect = v),
        Address("fallback", o => o.Fallback, (o, v) => o.Fallback = v),
        Switch("publisherSetsAccess", o => o.PublisherSetsAccess, (o, v) => o.PublisherSetsAccess = v)
    ];

    private static readonly PathOptions BuiltIn = new PathOptions
    {
        Source = "publisher",
        SourceOnDemand = false,
        SourceOnDemandStartTimeout = TimeSpan.FromSeconds(10),
        SourceOnDemandCloseAfter = TimeSpan.FromSeconds(10),
        MaxReaders = 0,
        OverridePublisher = true,
        SourceOverUdp = false,
        PublisherSetsAccess = false
    };

    /// <summary>The settings of a path with everything filled in from the defaults.</summary>
    public static PathOptions Merge(PathOptions path, PathOptions defaults)
    {
        PathOptions merged = new PathOptions();
        foreach (ISetting<PathOptions> setting in All)
        {
            setting.Copy(setting.IsSet(path) ? path : setting.IsSet(defaults) ? defaults : BuiltIn, merged);
        }

        return merged;
    }

    private static ISetting<PathOptions> Address(string name, Func<PathOptions, string> get, Action<PathOptions, string> set) =>
        new Setting<PathOptions, string>(name, get, set, SettingValues.ReadSecret, SettingValues.WriteAddress);

    private static ISetting<PathOptions> Switch(string name, Func<PathOptions, bool?> get, Action<PathOptions, bool?> set) =>
        new Setting<PathOptions, bool?>(name, get, set, SettingValues.ReadOptionalSwitch, value => JsonValue.Create(value));

    private static ISetting<PathOptions> Duration(string name, Func<PathOptions, TimeSpan?> get, Action<PathOptions, TimeSpan?> set) =>
        new Setting<PathOptions, TimeSpan?>(
            name, get, set, SettingValues.ReadOptionalDuration, value => value == null ? null : JsonValue.Create(SettingValues.FormatDuration(value.Value)));
}
