using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using CodeBrix.YamlParse.Core;
using CodeBrix.YamlParse.RepresentationModel;

namespace CodeBrix.VideoEncoding.StreamServer.Settings;

/// <summary>A value from a settings file or from the control API, in one form for both.</summary>
internal sealed class SettingNode
{
    // A YAML alias can point to a node that contains it.
    private const int MaxDepth = 16;

    private SettingNode(SettingNodeKind kind, int line)
    {
        Kind = kind;
        Line = line;
    }

    public SettingNodeKind Kind { get; }

    public int Line { get; }

    public string Text { get; private init; }

    public List<SettingNode> Items { get; } = new List<SettingNode>();

    public List<KeyValuePair<string, SettingNode>> Members { get; } = new List<KeyValuePair<string, SettingNode>>();

    /// <summary>True for nothing, false, empty text and an empty list: the values that switch something off.</summary>
    public bool IsOff => Kind switch
    {
        SettingNodeKind.Null => true,
        SettingNodeKind.Text => Text.Length == 0 || Text is "false" or "no" or "0" or "0s",
        SettingNodeKind.List => Items.Count == 0,
        _ => Members.Count == 0
    };

    public static SettingNode FromYaml(string yaml)
    {
        YamlStream stream = new YamlStream();
        try
        {
            stream.Load(new StringReader(yaml));
        }
        catch (YamlException e)
        {
            string problem = e.InnerException == null ? e.Message : e.InnerException.Message;
            throw new StreamServerSettingsException(null, "This is not valid YAML: " + problem, (int)e.Start.Line, e);
        }

        if (stream.Documents.Count == 0) return new SettingNode(SettingNodeKind.Map, 1);
        if (stream.Documents.Count > 1)
            throw new StreamServerSettingsException(null, "A settings file holds one document only.", (int)stream.Documents[1].RootNode.Start.Line);
        SettingNode root = FromYaml(stream.Documents[0].RootNode, 0);
        if (root.Kind == SettingNodeKind.Null) return new SettingNode(SettingNodeKind.Map, 1);
        if (root.Kind != SettingNodeKind.Map) throw new StreamServerSettingsException(null, "A settings file consists of lines like \"name: value\".", root.Line);
        return root;
    }

    public static SettingNode FromJson(ReadOnlyMemory<byte> json)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = MaxDepth });
            if (document.RootElement.ValueKind != JsonValueKind.Object) throw new StreamServerSettingsException(null, "A JSON object is expected.");
            return FromJson(document.RootElement);
        }
        catch (JsonException e)
        {
            throw new StreamServerSettingsException(null, "This is not valid JSON.", 0, e);
        }
    }

    private static SettingNode FromYaml(YamlNode node, int depth)
    {
        int line = (int)node.Start.Line;
        if (depth > MaxDepth) throw new StreamServerSettingsException(null, "The values are nested too deeply.", line);
        switch (node)
        {
            case YamlSequenceNode sequence:
                SettingNode list = new SettingNode(SettingNodeKind.List, line);
                foreach (YamlNode item in sequence.Children) list.Items.Add(FromYaml(item, depth + 1));
                return list;
            case YamlMappingNode mapping:
                SettingNode map = new SettingNode(SettingNodeKind.Map, line);
                foreach (KeyValuePair<YamlNode, YamlNode> member in mapping.Children)
                {
                    if (member.Key is not YamlScalarNode key) throw new StreamServerSettingsException(null, "A name is expected.", (int)member.Key.Start.Line);
                    SettingNode value = FromYaml(member.Value, depth + 1);
                    map.Members.Add(new KeyValuePair<string, SettingNode>(key.Value ?? string.Empty, value.At((int)key.Start.Line)));
                }

                return map;
            default:
                YamlScalarNode scalar = (YamlScalarNode)node;
                bool isNothing = (scalar.Style is ScalarStyle.Plain or ScalarStyle.Any) && (scalar.Value is null or "" or "~" or "null");
                return isNothing
                    ? new SettingNode(SettingNodeKind.Null, line)
                    : new SettingNode(SettingNodeKind.Text, line) { Text = scalar.Value ?? string.Empty };
        }
    }

    private static SettingNode FromJson(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                SettingNode map = new SettingNode(SettingNodeKind.Map, 0);
                foreach (JsonProperty property in element.EnumerateObject())
                    map.Members.Add(new KeyValuePair<string, SettingNode>(property.Name, FromJson(property.Value)));
                return map;
            case JsonValueKind.Array:
                SettingNode list = new SettingNode(SettingNodeKind.List, 0);
                foreach (JsonElement item in element.EnumerateArray()) list.Items.Add(FromJson(item));
                return list;
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                return new SettingNode(SettingNodeKind.Null, 0);
            case JsonValueKind.String:
                return new SettingNode(SettingNodeKind.Text, 0) { Text = element.GetString() };
            default:
                return new SettingNode(SettingNodeKind.Text, 0) { Text = element.GetRawText() };
        }
    }

    // An error in a value on several lines is found most easily at the name in front of it.
    private SettingNode At(int line)
    {
        if (Kind is SettingNodeKind.List or SettingNodeKind.Map) return this;
        return new SettingNode(Kind, line) { Text = Text };
    }
}
