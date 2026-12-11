using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StreamerLyfe;

public static class JsonUtil
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static readonly JsonSerializerOptions PrettyOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string ToJson<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T FromJson<T>(string json) where T : new()
    {
        if (string.IsNullOrWhiteSpace(json))
            return new T();
        try { return JsonSerializer.Deserialize<T>(json, Options) ?? new T(); }
        catch { return new T(); }
    }

    /// <summary>
    /// LLMs sometimes wrap JSON in prose or code fences. Pull out the outermost {...} object and parse it.
    /// </summary>
    public static JsonDocument TryParseLooseObject(string text)
    {
        if (string.IsNullOrEmpty(text))
            return null;
        int start = text.IndexOf('{');
        int end = text.LastIndexOf('}');
        if (start < 0 || end <= start)
            return null;
        try { return JsonDocument.Parse(text.Substring(start, end - start + 1)); }
        catch (JsonException) { return null; }
    }

    public static string GetString(this JsonElement e, string name, string fallback = "")
    {
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v))
            return v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString();
        return fallback;
    }

    public static float GetFloat(this JsonElement e, string name, float fallback = 0f)
    {
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v))
        {
            if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d)) return (float)d;
            if (v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var s)) return (float)s;
        }
        return fallback;
    }

    public static bool GetBool(this JsonElement e, string name, bool fallback = false)
    {
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v))
        {
            if (v.ValueKind == JsonValueKind.True) return true;
            if (v.ValueKind == JsonValueKind.False) return false;
            if (v.ValueKind == JsonValueKind.String) return string.Equals(v.GetString(), "true", StringComparison.OrdinalIgnoreCase);
        }
        return fallback;
    }
}
