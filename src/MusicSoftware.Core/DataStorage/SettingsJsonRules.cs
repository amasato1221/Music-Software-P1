using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MusicSoftware.Core.DataStorage;

/// <summary>
/// settings.json（最上位のキーが区画名、中身は camelCase）を、初期化・持ち出しのために組み替える決まり（Issue #183）。
/// </summary>
public static partial class SettingsJsonRules
{
    /// <summary>アプリ全体の区画</summary>
    public const string AppSection = "app";

    /// <summary>YouTube 取り込みの区画</summary>
    public const string YouTubeSection = "player.youtube";

    /// <summary>Mac 版の画面の配置の区画（Docking.DockLayoutState.SettingsId と同じ）</summary>
    public const string AvaloniaDockSection = "app.avaloniaDock";

    /// <summary>
    /// 初期値に戻しても残す、アプリ全体の項目。利用者が一度答えたこと（同意・案内を見たか）と、
    /// 受け取る版の系統、スマホのショートカットに入れた合言葉は、戻すと困るため残す。
    /// </summary>
    public static IReadOnlyList<string> KeptOnReset { get; } = new[]
    {
        "sendCrashReports", "welcomeShown", "lastSeenVersion", "seenWhatsNewTourIds", "updateChannel", "phoneImportKey",
    };

    /// <summary>
    /// パソコンごとに違うため、持ち出さない（読み込んでも今のパソコンの値を使う）アプリ全体の項目。
    /// </summary>
    public static IReadOnlyList<string> MachineSpecific { get; } = new[]
    {
        "window", "dockLayout", "dockLayoutVersion", "outputDeviceId", "outputMode", "asioDriverName", "midiInputDevice",
        "recentFiles", "phoneImportKey",
    };

    /// <summary>
    /// 読み込んでも今のパソコンの値を使う、利用者が一度答えたことの項目（持ち出しには入れてもよいが、読み込み側を優先する）。
    /// </summary>
    public static IReadOnlyList<string> KeptOnImport { get; } = new[]
    {
        "sendCrashReports", "welcomeShown", "lastSeenVersion", "seenWhatsNewTourIds", "updateChannel",
    };

    /// <summary>
    /// 初期値に戻した settings.json を作る。残す項目（<see cref="KeptOnReset"/> と YouTube 取り込みの同意）だけを持つ。
    /// </summary>
    /// <param name="current">今の settings.json</param>
    public static JsonObject Reset(JsonObject current)
    {
        ArgumentNullException.ThrowIfNull(current);
        var result = new JsonObject();
        if (current[AppSection] is JsonObject app)
        {
            JsonObject kept = CopyKeys(app, KeptOnReset);
            if (kept.Count > 0)
            {
                result[AppSection] = kept;
            }
        }

        if (current[YouTubeSection] is JsonObject youtube && youtube["consentAccepted"] is JsonNode consent)
        {
            result[YouTubeSection] = new JsonObject { ["consentAccepted"] = consent.DeepClone() };
        }

        return result;
    }

    /// <summary>
    /// 持ち出す settings.json を作る。パソコンごとに違う項目（<see cref="MachineSpecific"/>・Mac 版の画面の配置）と、
    /// ファイルやフォルダの場所（このパソコンの中の絶対パス）を除く。
    /// </summary>
    /// <param name="current">今の settings.json</param>
    public static JsonObject ForExport(JsonObject current)
    {
        ArgumentNullException.ThrowIfNull(current);
        var result = (JsonObject)current.DeepClone();
        result.Remove(AvaloniaDockSection);
        if (result[AppSection] is JsonObject app)
        {
            foreach (string key in MachineSpecific)
            {
                app.Remove(key);
            }
        }

        RemovePaths(result);
        return result;
    }

    /// <summary>
    /// 読み込んだ settings.json と今の settings.json を合わせる。読み込んだ側を元に、
    /// パソコンごとの項目・一度答えたこと・Mac 版の画面の配置・ファイルやフォルダの場所は今の値を使う。
    /// </summary>
    /// <param name="current">今の settings.json</param>
    /// <param name="imported">読み込んだ settings.json</param>
    public static JsonObject MergeImported(JsonObject current, JsonObject imported)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(imported);
        JsonObject result = ForExport(imported); // 持ち出し側で除き忘れたものがあっても入れない
        if (current[AppSection] is JsonObject currentApp)
        {
            JsonObject app = result[AppSection] as JsonObject ?? new JsonObject();
            foreach (string key in MachineSpecific.Concat(KeptOnImport))
            {
                app.Remove(key);
                if (currentApp[key] is JsonNode value)
                {
                    app[key] = value.DeepClone();
                }
            }

            if (app.Count > 0)
            {
                result[AppSection] = app;
            }
        }

        if (current[AvaloniaDockSection] is JsonNode dock)
        {
            result[AvaloniaDockSection] = dock.DeepClone();
        }

        CopyPaths(current, result);
        return result;
    }

    /// <summary>このパソコンの中の絶対パスに見えるか（C:\…、\\server\…、/…、~/…）</summary>
    /// <param name="text">文字列</param>
    public static bool LooksLikePath(string? text) =>
        !string.IsNullOrEmpty(text) && PathPattern().IsMatch(text);

    [GeneratedRegex(@"^([A-Za-z]:[\\/]|\\\\|/|~/)")]
    private static partial Regex PathPattern();

    private static JsonObject CopyKeys(JsonObject source, IEnumerable<string> keys)
    {
        var copy = new JsonObject();
        foreach (string key in keys)
        {
            if (source[key] is JsonNode value)
            {
                copy[key] = value.DeepClone();
            }
        }

        return copy;
    }

    private static bool IsPathValue(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue(out string? text) && LooksLikePath(text);

    /// <summary>
    /// 場所を除く。項目の値が場所ならその項目を、配列の要素が場所か場所を持つ物ならその要素を除く
    /// （場所だけ消して半端な要素が残ると、読み込んだときに困るため）。
    /// </summary>
    private static void RemovePaths(JsonNode? node)
    {
        if (node is JsonObject obj)
        {
            foreach (string key in obj.Select(p => p.Key).ToList())
            {
                if (IsPathValue(obj[key]))
                {
                    obj.Remove(key);
                }
                else
                {
                    RemovePaths(obj[key]);
                }
            }
        }
        else if (node is JsonArray array)
        {
            for (int i = array.Count - 1; i >= 0; i--)
            {
                JsonNode? item = array[i];
                bool hasPath = IsPathValue(item) || (item is JsonObject o && o.Any(p => IsPathValue(p.Value)));
                if (hasPath)
                {
                    array.RemoveAt(i);
                }
                else
                {
                    RemovePaths(item);
                }
            }
        }
    }

    /// <summary>今の値のうち場所である項目を、読み込んだ側の同じ所へ写す（読み込んだ側にその項目がないときだけ）。配列の中は写さない。</summary>
    private static void CopyPaths(JsonObject from, JsonObject to)
    {
        foreach (KeyValuePair<string, JsonNode?> pair in from)
        {
            if (IsPathValue(pair.Value))
            {
                if (!to.ContainsKey(pair.Key))
                {
                    to[pair.Key] = pair.Value!.DeepClone();
                }
            }
            else if (pair.Value is JsonObject child)
            {
                if (to[pair.Key] is JsonObject target)
                {
                    CopyPaths(child, target);
                }
                else if (!to.ContainsKey(pair.Key))
                {
                    // 読み込んだ側にない物は、場所だけを持つ物として作る（場所がなければ作らない）
                    var created = new JsonObject();
                    CopyPaths(child, created);
                    if (created.Count > 0)
                    {
                        to[pair.Key] = created;
                    }
                }
            }
        }
    }
}
