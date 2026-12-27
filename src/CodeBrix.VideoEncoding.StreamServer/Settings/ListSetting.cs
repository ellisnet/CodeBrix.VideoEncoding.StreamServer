using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace CodeBrix.VideoEncoding.StreamServer.Settings;

/// <summary>A setting with a list of values. A new list replaces the old one completely.</summary>
internal sealed class ListSetting<TOptions, TItem> : ISetting<TOptions>
{
    private readonly Func<TOptions, IList<TItem>> get;
    private readonly Func<SettingNode, string, TItem> read;
    private readonly Func<TItem, JsonNode> write;
    private readonly Func<TItem, TItem> copy;

    public ListSetting(
        string name,
        Func<TOptions, IList<TItem>> get,
        Func<SettingNode, string, TItem> read,
        Func<TItem, JsonNode> write,
        Func<TItem, TItem> copy = null)
    {
        Name = name;
        this.get = get;
        this.read = read;
        this.write = write;
        this.copy = copy;
    }

    public string Name { get; }

    public void Read(TOptions options, SettingNode node, string fullName)
    {
        List<TItem> items = SettingValues.ReadList(node, fullName, read);
        IList<TItem> target = get(options);
        target.Clear();
        foreach (TItem item in items) target.Add(item);
    }

    public JsonNode Write(TOptions options) => SettingValues.WriteList(get(options), write);

    public bool IsSet(TOptions options) => true;

    public void Copy(TOptions from, TOptions to)
    {
        IList<TItem> target = get(to);
        target.Clear();
        foreach (TItem item in get(from)) target.Add(copy == null || item == null ? item : copy(item));
    }
}
