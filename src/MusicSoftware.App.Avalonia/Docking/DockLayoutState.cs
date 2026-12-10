using System.Text.Json;
using System.Text.Json.Serialization;

namespace MusicSoftware.App.Avalonia.Docking;

/// <summary>保存する配置の部品の種類。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DockNodeKind>))]
public enum DockNodeKind
{
    /// <summary>横に並べる</summary>
    Row,

    /// <summary>縦に並べる</summary>
    Column,

    /// <summary>モード画面のタブのまとまり</summary>
    Documents,

    /// <summary>パネルのタブのまとまり</summary>
    Panels,
}

/// <summary>
/// 保存する配置の部品 1 つ。並べる部品（Row・Column）は Children、タブのまとまり（Documents・Panels）は Ids を持つ。
/// </summary>
public sealed class DockNodeState
{
    /// <summary>種類</summary>
    public DockNodeKind Kind { get; set; }

    /// <summary>親の中での大きさの割合（0～1。NaN は均等）</summary>
    public double Proportion { get; set; } = double.NaN;

    /// <summary>並べる部品の中身</summary>
    public List<DockNodeState>? Children { get; set; }

    /// <summary>タブのまとまりのモードID（並び順）</summary>
    public List<string>? Ids { get; set; }

    /// <summary>タブのまとまりで選ばれているモードID</summary>
    public string? ActiveId { get; set; }
}

/// <summary>
/// Avalonia 版の画面の配置（モード画面とパネルの並び・大きさ・隠したパネル）。
/// WPF 版（AvalonDock の XML）とは形式が違うため、別の名前で保存する（<see cref="SettingsId"/>）。
/// 切り離したウィンドウと自動で隠したパネルは保存せず、次の起動では最初の場所に戻す。
/// </summary>
public sealed class DockLayoutState
{
    /// <summary>設定ファイルの中での名前</summary>
    public const string SettingsId = "app.avaloniaDock";

    /// <summary>今の形式の版</summary>
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>形式の版</summary>
    public int Version { get; set; } = CurrentVersion;

    /// <summary>配置の一番外側（null は保存なし）</summary>
    public DockNodeState? Root { get; set; }

    /// <summary>隠したパネルのモードID</summary>
    public List<string> HiddenPanels { get; set; } = new();

    /// <summary>使える配置か（中身があり、形式の版が今と同じ）。</summary>
    public bool IsUsable => Root is not null && Version == CurrentVersion;

    /// <summary>文字列にする。</summary>
    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>文字列から読む。空・壊れているときは null。</summary>
    public static DockLayoutState? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<DockLayoutState>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>設定ファイルに保存する入れ物（配置の文字列）。</summary>
public sealed class DockLayoutSettings
{
    /// <summary>配置（<see cref="DockLayoutState.ToJson"/> の文字列）。null は保存なし</summary>
    public string? Layout { get; set; }
}
