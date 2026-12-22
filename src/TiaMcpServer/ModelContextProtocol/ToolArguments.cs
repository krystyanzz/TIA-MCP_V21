using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TiaMcpServer.ModelContextProtocol
{
    // The SDK answers a wrong argument name with "An error occurred" and ignores extra ones.
    public static class ToolArguments
    {
        public static string? Problem(JsonElement schema, IEnumerable<string>? supplied)
        {
            if (schema.ValueKind != JsonValueKind.Object || !schema.TryGetProperty("properties", out var properties)) return null;
            var known = properties.EnumerateObject().Select(p => p.Name).ToList();
            var given = supplied?.ToList() ?? new List<string>();
            var required = schema.TryGetProperty("required", out var list)
                ? list.EnumerateArray().Select(e => e.GetString()!).ToList()
                : new List<string>();

            var missing = required.Where(name => !given.Contains(name, StringComparer.Ordinal)).ToList();
            var unknown = given.Where(name => !known.Contains(name, StringComparer.Ordinal)).ToList();
            if (missing.Count == 0 && unknown.Count == 0) return null;

            var parts = new List<string>();
            if (missing.Count > 0) parts.Add("Missing required argument(s): " + string.Join(", ", missing) + ".");
            if (unknown.Count > 0) parts.Add("Unknown argument(s): " + string.Join(", ", unknown) + ".");
            parts.Add("Accepted: " + Describe(schema) + ".");
            return string.Join(" ", parts);
        }

        public static string Describe(JsonElement schema)
        {
            if (schema.ValueKind != JsonValueKind.Object || !schema.TryGetProperty("properties", out var properties)) return "none";
            var required = schema.TryGetProperty("required", out var list)
                ? list.EnumerateArray().Select(e => e.GetString()).ToList()
                : new List<string?>();
            var text = string.Join(", ", properties.EnumerateObject().Select(p =>
            {
                var type = p.Value.TryGetProperty("type", out var t) ? t.ToString() : "any";
                return $"{p.Name} ({type}{(required.Contains(p.Name) ? ", required" : "")})";
            }));
            return text.Length == 0 ? "none" : text;
        }
    }
}
