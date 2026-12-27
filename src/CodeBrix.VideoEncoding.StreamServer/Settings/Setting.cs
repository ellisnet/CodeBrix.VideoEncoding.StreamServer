using System;
using System.Text.Json.Nodes;

namespace CodeBrix.VideoEncoding.StreamServer.Settings;

/// <summary>A setting with one value.</summary>
internal sealed class Setting<TOptions, TValue> : ISetting<TOptions>
{
    private readonly Func<TOptions, TValue> get;
    private readonly Action<TOptions, TValue> set;
    private readonly Func<SettingNode, string, TValue> read;
    private readonly Func<TValue, JsonNode> write;

    public Setting(
        string name,
        Func<TOptions, TValue> get,
        Action<TOptions, TValue> set,
        Func<SettingNode, string, TValue> read,
        Func<TValue, JsonNode> write)
    {
        Name = name;
        this.get = get;
        this.set = set;
        this.read = read;
        this.write = write;
    }

    public string Name { get; }

    public void Read(TOptions options, SettingNode node, string fullName) => set(options, read(node, fullName));

    public JsonNode Write(TOptions options) => write(get(options));

    public void Copy(TOptions from, TOptions to) => set(to, get(from));

    public bool IsSet(TOptions options) => get(options) != null;
}
