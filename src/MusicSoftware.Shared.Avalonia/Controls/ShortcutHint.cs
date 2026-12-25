using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Shared.Avalonia.Input;

namespace MusicSoftware.Shared.Avalonia.Controls;

/// <summary>
/// ツールチップ・メニューのキー表示を、今のキー割り当てから作る添付プロパティ（Issue #182、Mac 版。WPF 版と同じ使い方）。
/// <code>
/// &lt;Button sc:ShortcutHint.Text="再生・停止" sc:ShortcutHint.Commands="Sequencer.PlayStop" /&gt;
/// &lt;MenuItem sc:ShortcutHint.Gesture="Sequencer.Copy" /&gt;
/// </code>
/// Mac では「Ctrl+」を ⌘ のように OS の表記にする。Gesture は MenuItem の InputGesture（先頭のキー）にする。
/// </summary>
public sealed class ShortcutHint : AvaloniaObject
{
    /// <summary>ツールチップの説明（キーの前に出す文）</summary>
    public static readonly AttachedProperty<string?> TextProperty =
        AvaloniaProperty.RegisterAttached<ShortcutHint, Control, string?>("Text");

    /// <summary>ツールチップに添えるキーのコマンドID（「,」区切り）</summary>
    public static readonly AttachedProperty<string?> CommandsProperty =
        AvaloniaProperty.RegisterAttached<ShortcutHint, Control, string?>("Commands");

    /// <summary>MenuItem の InputGesture に出すキーのコマンドID（「,」区切り、先頭のキーのあるコマンドを使う）</summary>
    public static readonly AttachedProperty<string?> GestureProperty =
        AvaloniaProperty.RegisterAttached<ShortcutHint, Control, string?>("Gesture");

    // 割り当ての変更を受ける手続き（画面に出ている間だけ購読する）
    private static readonly AttachedProperty<EventHandler?> SubscriptionProperty =
        AvaloniaProperty.RegisterAttached<ShortcutHint, Control, EventHandler?>("Subscription");

    static ShortcutHint()
    {
        TextProperty.Changed.AddClassHandler<Control>((c, _) => OnChanged(c));
        CommandsProperty.Changed.AddClassHandler<Control>((c, _) => OnChanged(c));
        GestureProperty.Changed.AddClassHandler<Control>((c, _) => OnChanged(c));
    }

    private ShortcutHint()
    {
    }

    /// <summary>キーの表記元（試験で差し替える。既定はアプリ全体のもの）</summary>
    public static ShortcutHints Source { get; set; } = ShortcutHints.Default;

    /// <summary>表記を合わせる OS（試験で差し替える）</summary>
    public static OsKind Os { get; set; } = OsInfo.Current;

    /// <summary>説明を読む。</summary>
    public static string? GetText(Control element) => element.GetValue(TextProperty);

    /// <summary>説明を書く。</summary>
    public static void SetText(Control element, string? value) => element.SetValue(TextProperty, value);

    /// <summary>コマンドIDを読む。</summary>
    public static string? GetCommands(Control element) => element.GetValue(CommandsProperty);

    /// <summary>コマンドIDを書く。</summary>
    public static void SetCommands(Control element, string? value) => element.SetValue(CommandsProperty, value);

    /// <summary>メニューのキーのコマンドIDを読む。</summary>
    public static string? GetGesture(Control element) => element.GetValue(GestureProperty);

    /// <summary>メニューのキーのコマンドIDを書く。</summary>
    public static void SetGesture(Control element, string? value) => element.SetValue(GestureProperty, value);

    /// <summary>ツールチップの文（OS の表記にしたもの）。</summary>
    public static string ToolTipText(string? text, string? commandIds) =>
        KeyMapping.GestureText(Source.ToolTipText(text, commandIds), Os);

    /// <summary>
    /// メニューに出すキー（「,」区切りのうち、最初にキーのあるコマンドの先頭のキー）。どれにもキーがなければ null。
    /// </summary>
    public static KeyGesture? GestureOf(string? commandIds)
    {
        if (Source.Bindings is null || string.IsNullOrWhiteSpace(commandIds))
        {
            return null;
        }

        foreach (string id in commandIds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            IReadOnlyList<KeyChord> keys = Source.Bindings.KeysOf(id);
            if (keys.Count > 0)
            {
                return KeyMapping.ToKeyGesture(keys[0], Os);
            }
        }

        return null;
    }

    /// <summary>今の割り当てで表示を作り直す。</summary>
    public static void Refresh(Control element)
    {
        string? commands = GetCommands(element);
        if (commands is not null)
        {
            ToolTip.SetTip(element, ToolTipText(GetText(element), commands));
        }

        string? gesture = GetGesture(element);
        if (gesture is not null && element is MenuItem item)
        {
            item.InputGesture = GestureOf(gesture);
        }
    }

    private static void OnChanged(Control control)
    {
        Refresh(control);
        if (control.GetValue(SubscriptionProperty) is not null)
        {
            return;
        }

        EventHandler handler = (_, _) =>
        {
            // 割り当ての変更は画面スレッドから届くが、部品の持ち主のスレッドでないときは移して行う
            if (control.CheckAccess())
            {
                Refresh(control);
            }
            else
            {
                Dispatcher.UIThread.Post(() => Refresh(control));
            }
        };
        control.SetValue(SubscriptionProperty, handler);
        control.Loaded += (_, _) =>
        {
            Refresh(control);
            Source.Changed -= handler;
            Source.Changed += handler;
        };
        control.Unloaded += (_, _) => Source.Changed -= handler;
        if (control.IsLoaded)
        {
            Source.Changed += handler;
        }
    }
}
