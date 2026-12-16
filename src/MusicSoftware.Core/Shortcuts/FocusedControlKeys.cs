namespace MusicSoftware.Core.Shortcuts;

/// <summary>フォーカスのある部品の種類（キーをショートカットより先に部品へ渡すかを決める）</summary>
public enum FocusedControlKind
{
    /// <summary>キーを先に受け取る部品ではない（文字入力欄・つまみは別に扱う）</summary>
    None,

    /// <summary>ボタン・トグルボタン・チェックボックス（Space・Enter で押す）</summary>
    Button,

    /// <summary>スライダー（矢印・Home・End・PageUp・PageDown で動かす）</summary>
    Slider,

    /// <summary>文字を入れないコンボボックス（↑↓などで選ぶ・F4 や Alt+↓ で開く）</summary>
    ComboBox,

    /// <summary>一覧（↑↓などで選ぶ。Shift で選ぶ範囲を広げる）</summary>
    List,
}

/// <summary>
/// Tab で選んだ部品のキー操作を、ショートカットより先にその部品へ渡すかを決める（Issue #185）。
/// <list type="bullet">
/// <item>マウスで押してフォーカスが移っただけのときは、今までどおりショートカットを優先する（押したボタンが Space でもう一度押されないように）</item>
/// <item>Ctrl を押しているときはショートカットを優先する（Ctrl+← で前の曲など）</item>
/// <item>Shift はボタン・スライダーではショートカット（Shift+↑ でキーを上げるなど）、一覧では選ぶ範囲を広げる</item>
/// </list>
/// </summary>
public static class FocusedControlKeys
{
    private static readonly HashSet<string> ButtonKeys = new(StringComparer.Ordinal) { "Space", "Enter", "Return" };

    // キー名は WPF・Avalonia の名前（PageUp は Prior、PageDown は Next）
    private static readonly HashSet<string> MoveKeys = new(StringComparer.Ordinal)
    {
        "Left", "Right", "Up", "Down", "Home", "End", "Prior", "Next", "PageUp", "PageDown",
    };

    private static readonly HashSet<string> SelectKeys = new(StringComparer.Ordinal)
    {
        "Up", "Down", "Home", "End", "Prior", "Next", "PageUp", "PageDown",
    };

    /// <summary>
    /// 押したキーを、ショートカットより先にフォーカスのある部品へ渡すか。
    /// </summary>
    /// <param name="kind">フォーカスのある部品の種類</param>
    /// <param name="key">キー名（WPF・Avalonia の名前）</param>
    /// <param name="ctrl">Ctrl（Mac は ⌘）を押しているか</param>
    /// <param name="shift">Shift を押しているか</param>
    /// <param name="alt">Alt（Mac は option）を押しているか</param>
    /// <param name="focusedByKeyboard">フォーカスを Tab で移したか（マウスで押して移したなら false）</param>
    /// <returns>部品へ渡すなら true（ショートカットには回さない）</returns>
    public static bool ControlHandles(FocusedControlKind kind, string key, bool ctrl, bool shift, bool alt, bool focusedByKeyboard)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!focusedByKeyboard || ctrl)
        {
            return false;
        }

        return kind switch
        {
            FocusedControlKind.Button => !shift && !alt && ButtonKeys.Contains(key),
            FocusedControlKind.Slider => !shift && !alt && MoveKeys.Contains(key),
            FocusedControlKind.ComboBox => !shift && (alt ? key is "Up" or "Down" : key == "F4" || SelectKeys.Contains(key)),
            FocusedControlKind.List => !alt && SelectKeys.Contains(key),
            _ => false,
        };
    }
}

/// <summary>
/// フォーカスを Tab で移したか、マウスで押して移したかを覚える（<see cref="FocusedControlKeys"/> に渡す）。
/// 画面は、キーを押したとき（ショートカットへ回す前）に <see cref="OnKeyDown"/>、マウス・トラックパッドを押したときに <see cref="OnPointerPressed"/> を呼ぶ。
/// </summary>
public sealed class FocusInputTracker
{
    /// <summary>今のフォーカスを Tab で移したか（起動したときは false）</summary>
    public bool FocusedByKeyboard { get; private set; }

    /// <summary>キーを押した。Tab・Shift+Tab ならキーボードで選んだことにする（Ctrl+Tab はモードの切り替えなので変えない）。</summary>
    public void OnKeyDown(string key, bool ctrl)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key == "Tab" && !ctrl)
        {
            FocusedByKeyboard = true;
        }
    }

    /// <summary>マウス・トラックパッドで押した（押した部品にフォーカスが移るので、キーボードで選んだ印を消す）。</summary>
    public void OnPointerPressed() => FocusedByKeyboard = false;
}
