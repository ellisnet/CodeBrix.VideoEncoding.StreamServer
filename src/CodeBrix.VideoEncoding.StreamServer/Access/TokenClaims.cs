using System;
using System.Collections.Generic;
using System.Text.Json;
using CodeBrix.VideoEncoding.StreamServer.Settings;

namespace CodeBrix.VideoEncoding.StreamServer.Access;

/// <summary>Finds things in the content of a JSON web token.</summary>
internal static class TokenClaims
{
    /// <summary>
    /// The values of a claim as text; empty when there is none. A name with full stops also looks inside other claims, and
    /// the scopes in one text count as several.
    /// </summary>
    public static List<string> GetValues(JsonElement claims, string name)
    {
        List<string> values = new List<string>();
        if (!TryFind(claims, name, out JsonElement found)) return values;
        if (found.ValueKind != JsonValueKind.Array)
        {
            string text = ToText(found);
            if (name is "scope" or "scp") values.AddRange(text.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            else values.Add(text);
            return values;
        }

        foreach (JsonElement item in found.EnumerateArray()) values.Add(ToText(item));
        return values;
    }

    /// <summary>The permissions in a claim, or null when the claim is missing.</summary>
    /// <exception cref="FormatException">The claim is there, but is not a list of permissions.</exception>
    public static List<PermissionRule> GetPermissions(JsonElement claims, string name)
    {
        if (!TryFind(claims, name, out JsonElement found)) return null;

        // Some providers can issue text only. The list is inside it then.
        if (found.ValueKind == JsonValueKind.String)
        {
            try
            {
                using JsonDocument inner = JsonDocument.Parse(found.GetString());
                found = inner.RootElement.Clone();
            }
            catch (JsonException e)
            {
                throw new FormatException("The claim with the permissions is not JSON.", e);
            }
        }

        if (found.ValueKind != JsonValueKind.Array) throw new FormatException("The claim with the permissions is not a list.");
        List<PermissionRule> rules = new List<PermissionRule>();
        foreach (JsonElement item in found.EnumerateArray())
        {
            // An action of another program allows nothing here, and harms nothing.
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("action", out JsonElement action) ||
                !SettingValues.TryParseAction(ToText(action), out StreamServerAction parsed)) continue;
            string path = null;
            if (item.TryGetProperty("path", out JsonElement given))
            {
                if (given.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)) continue;
                path = given.GetString();
            }

            rules.Add(new PermissionRule(new StreamPermission(parsed, path)));
        }

        return rules;
    }

    private static bool TryFind(JsonElement claims, string name, out JsonElement found)
    {
        found = default;
        if (claims.ValueKind != JsonValueKind.Object) return false;
        if (claims.TryGetProperty(name, out found)) return true;
        for (int dot = name.IndexOf('.'); dot >= 0; dot = name.IndexOf('.', dot + 1))
        {
            if (claims.TryGetProperty(name.AsSpan(0, dot), out JsonElement inner) && TryFind(inner, name.Substring(dot + 1), out found)) return true;
        }

        return false;
    }

    private static string ToText(JsonElement element) => element.ValueKind == JsonValueKind.String ? element.GetString() : element.GetRawText();
}
