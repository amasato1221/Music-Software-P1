using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using MusicSoftware.Synth.Engine;

namespace MusicSoftware.Synth.Presets;

/// <summary>
/// 音色（<see cref="SynthPatch"/>）と JSON の変換。
/// 読み込みは項目ごとに行い、読めない項目・ない項目は既定値にする（版数が新しくても読める項目は読む）。
/// </summary>
public static class PatchSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly PropertyInfo[] Properties = typeof(SynthPatch)
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.CanWrite)
        .ToArray();

    /// <summary>JSON の文字列にする。</summary>
    public static string ToJson(SynthPatch patch)
    {
        ArgumentNullException.ThrowIfNull(patch);
        return JsonSerializer.Serialize(patch, Options);
    }

    /// <summary>
    /// JSON の文字列から読む。JSON として壊れている・オブジェクトでない場合は null。
    /// </summary>
    public static SynthPatch? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var patch = new SynthPatch();
            foreach (JsonProperty item in document.RootElement.EnumerateObject())
            {
                PropertyInfo? property = Array.Find(
                    Properties, p => string.Equals(p.Name, item.Name, StringComparison.OrdinalIgnoreCase));
                if (property is not null)
                {
                    TrySet(patch, property, item.Value);
                }
            }

            return patch.Normalize();
        }
    }

    /// <summary>1項目を設定する。型が合わなければ何もしない（既定値のまま）。</summary>
    private static void TrySet(SynthPatch patch, PropertyInfo property, JsonElement value)
    {
        try
        {
            object? converted = value.Deserialize(property.PropertyType, Options);
            if (converted is not null)
            {
                property.SetValue(patch, converted);
            }
        }
        catch (JsonException)
        {
            // 読めない項目は既定値のままにする
        }
    }
}
