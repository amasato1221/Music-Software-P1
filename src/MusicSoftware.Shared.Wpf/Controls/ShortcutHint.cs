using System.Windows;
using System.Windows.Controls;
using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.Shared.Wpf.Controls;

/// <summary>
/// ツールチップ・メニューのキー表示を、今のキー割り当てから作る添付プロパティ（Issue #182、詳細設計書 2.9.1）。
/// <code>
/// &lt;Button ToolTip="（Commands があれば上書きされる）" sc:ShortcutHint.Text="再生・停止" sc:ShortcutHint.Commands="Sequencer.PlayStop" /&gt;
/// &lt;MenuItem sc:ShortcutHint.Gesture="Sequencer.Copy" /&gt;
/// </code>
/// Text＋Commands で ToolTip を「再生・停止（Space）」にする。Gesture は MenuItem の InputGestureText をキーだけにする。
/// Commands・Gesture は「,」区切りで複数書ける（キーは「／」で並ぶ）。キー割り当てを変えると、表示中の画面もすぐ変わる。
/// </summary>
public static class ShortcutHint
{
    /// <summary>ツールチップの説明（キーの前に出す文）</summary>
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(ShortcutHint), new PropertyMetadata(null, OnChanged));

    /// <summary>ツールチップに添えるキーのコマンドID（「,」区切り）</summary>
    public static readonly DependencyProperty CommandsProperty = DependencyProperty.RegisterAttached(
        "Commands", typeof(string), typeof(ShortcutHint), new PropertyMetadata(null, OnChanged));

    /// <summary>MenuItem の InputGestureText に出すキーのコマンドID（「,」区切り）</summary>
    public static readonly DependencyProperty GestureProperty = DependencyProperty.RegisterAttached(
        "Gesture", typeof(string), typeof(ShortcutHint), new PropertyMetadata(null, OnChanged));

    // 割り当ての変更を受ける手続き（表示中だけ購読し、閉じたら外す）
    private static readonly DependencyProperty SubscriptionProperty = DependencyProperty.RegisterAttached(
        "Subscription", typeof(EventHandler), typeof(ShortcutHint), new PropertyMetadata(null));

    /// <summary>キーの表記元（試験で差し替える。既定はアプリ全体のもの）</summary>
    public static ShortcutHints Source { get; set; } = ShortcutHints.Default;

    /// <summary>説明を読む。</summary>
    public static string? GetText(DependencyObject element) => (string?)element.GetValue(TextProperty);

    /// <summary>説明を書く。</summary>
    public static void SetText(DependencyObject element, string? value) => element.SetValue(TextProperty, value);

    /// <summary>コマンドIDを読む。</summary>
    public static string? GetCommands(DependencyObject element) => (string?)element.GetValue(CommandsProperty);

    /// <summary>コマンドIDを書く。</summary>
    public static void SetCommands(DependencyObject element, string? value) => element.SetValue(CommandsProperty, value);

    /// <summary>メニューのキーのコマンドIDを読む。</summary>
    public static string? GetGesture(DependencyObject element) => (string?)element.GetValue(GestureProperty);

    /// <summary>メニューのキーのコマンドIDを書く。</summary>
    public static void SetGesture(DependencyObject element, string? value) => element.SetValue(GestureProperty, value);

    /// <summary>今の割り当てで表示を作り直す（Loaded・割り当て変更・プロパティ変更のとき）。</summary>
    public static void Refresh(DependencyObject element)
    {
        string? commands = GetCommands(element);
        if (commands is not null && element is FrameworkElement fe)
        {
            fe.ToolTip = Source.ToolTipText(GetText(element), commands);
        }

        string? gesture = GetGesture(element);
        if (gesture is not null && element is MenuItem item)
        {
            item.InputGestureText = Source.KeysText(gesture);
        }
    }

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        Refresh(d);
        if (d is FrameworkElement fe && fe.GetValue(SubscriptionProperty) is null)
        {
            // 表示中だけ割り当ての変更を受ける（閉じた画面を残さないため）
            // 割り当ての変更は画面スレッドから届くが、部品の持ち主のスレッドでないときは移して行う
            EventHandler handler = (_, _) =>
            {
                if (fe.Dispatcher.CheckAccess())
                {
                    Refresh(fe);
                }
                else
                {
                    fe.Dispatcher.BeginInvoke(() => Refresh(fe));
                }
            };
            fe.SetValue(SubscriptionProperty, handler);
            fe.Loaded += (_, _) =>
            {
                Refresh(fe);
                Source.Changed -= handler;
                Source.Changed += handler;
            };
            fe.Unloaded += (_, _) => Source.Changed -= handler;
            if (fe.IsLoaded)
            {
                Source.Changed += handler;
            }
        }
    }
}
