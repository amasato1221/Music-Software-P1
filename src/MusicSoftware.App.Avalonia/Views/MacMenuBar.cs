using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>
/// Mac の画面上部のメニューバー（NativeMenu）を作る（Issue #123、Mac対応設計書 3.10）。
/// ウィンドウ内のメニュー（MenuItem）を写して上部のバーに出し、アプリ名のメニューには
/// 「について」「設定…（⌘,）」「キー割り当て…」「隠す（⌘H）」「終了（⌘Q）」を置く。
/// 写した項目は、開く直前（NeedsUpdate）に元のメニューの「開いた」処理を走らせてから作り直すので、
/// 元に戻すの表示・操作の履歴・パネルのチェックも今の状態になる。
/// </summary>
internal static partial class MacMenuBar
{
    /// <summary>アプリの名前（アプリ名のメニューの項目に使う）</summary>
    internal const string AppName = "Music Software P1";

    /// <summary>
    /// メニューの表示から、Windows 用のアクセスキーの印（「(_F)」や「_」）を取る。
    /// 例：「設定(_S)…」→「設定…」、「_Undo」→「Undo」。「__」は「_」そのものとして残す。
    /// </summary>
    public static string StripAccessKey(string? header)
    {
        if (string.IsNullOrEmpty(header))
        {
            return string.Empty;
        }

        string text = AccessKeyInParens().Replace(header, string.Empty);
        return SingleUnderscore().Replace(text, string.Empty).Replace("__", "_", StringComparison.Ordinal);
    }

    /// <summary>
    /// ウィンドウ内のメニューの項目を、上部のバーの項目に写す（外す項目は写さない）。
    /// </summary>
    /// <param name="items">元の項目（MenuItem と Separator）</param>
    /// <param name="exclude">写さない項目（アプリ名のメニューへ移したもの）</param>
    public static NativeMenu Mirror(IEnumerable<object?> items, IReadOnlySet<MenuItem> exclude)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(exclude);
        var menu = new NativeMenu();
        Fill(menu, items, exclude);
        return menu;
    }

    /// <summary>
    /// 1つの項目を写す。子があればサブメニューにし、開く直前に元のメニューの SubmenuOpened を送ってから中身を作り直す。
    /// コマンドのない項目は、押したら元の項目の Click を送る。
    /// </summary>
    public static NativeMenuItem MirrorItem(MenuItem source, IReadOnlySet<MenuItem> exclude)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(exclude);
        var item = new NativeMenuItem
        {
            Header = StripAccessKey(source.Header as string),
            Gesture = source.InputGesture,
            Command = source.Command,
            CommandParameter = source.CommandParameter,
            IsVisible = source.IsVisible,
            ToolTip = ToolTip.GetTip(source) as string,
        };
        if (source.ToggleType == MenuItemToggleType.CheckBox)
        {
            item.ToggleType = MenuItemToggleType.CheckBox;
            item.IsChecked = source.IsChecked;
        }

        // コマンドがあれば押せるかはコマンドに任せる（IsEnabled を写すと CanExecute の結果を上書きしてしまう）
        if (source.Command is null)
        {
            item.IsEnabled = source.IsEnabled;
            item.Click += (_, _) => source.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        }

        // 子を持つ項目（今は空でも開くと中身を作るもの＝操作の履歴を含む）はサブメニューにする
        if (source.Items.Count > 0 || IsSubmenuHost(source))
        {
            var sub = new NativeMenu();
            Fill(sub, source.Items, exclude);
            sub.NeedsUpdate += (_, _) =>
            {
                source.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent, source));
                sub.Items.Clear();
                Fill(sub, source.Items, exclude);
            };
            item.Menu = sub;
        }

        return item;
    }

    /// <summary>
    /// アプリ名のメニュー（画面上部のいちばん左）を作る。
    /// </summary>
    /// <param name="about">「について」（バージョン情報）</param>
    /// <param name="settings">設定を開く</param>
    /// <param name="settingsGesture">設定のキー（キー割り当てに合わせる。なければ出さない）</param>
    /// <param name="keyAssign">キー割り当てを開く</param>
    /// <param name="hide">アプリを隠す</param>
    /// <param name="exit">終了（ウィンドウを閉じるのと同じ確認と保存を通る）</param>
    public static NativeMenu BuildAppMenu(ICommand about, ICommand settings, KeyGesture? settingsGesture, ICommand keyAssign, Action hide, ICommand exit)
    {
        ArgumentNullException.ThrowIfNull(hide);
        var menu = new NativeMenu();
        menu.Items.Add(new NativeMenuItem($"{AppName} について") { Command = about });
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(new NativeMenuItem("設定…") { Command = settings, Gesture = settingsGesture });
        menu.Items.Add(new NativeMenuItem("キー割り当て…") { Command = keyAssign });
        menu.Items.Add(new NativeMenuItemSeparator());
        var hideItem = new NativeMenuItem($"{AppName} を隠す") { Gesture = new KeyGesture(Key.H, KeyModifiers.Meta) };
        hideItem.Click += (_, _) => hide();
        menu.Items.Add(hideItem);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(new NativeMenuItem($"{AppName} を終了") { Command = exit, Gesture = new KeyGesture(Key.Q, KeyModifiers.Meta) });
        return menu;
    }

    /// <summary>
    /// Mac のファイルメニュー。ウィンドウ内のファイルメニュー（新規・開く・最近使ったファイル・保存など）を写し、
    /// 最後にウィンドウを閉じる（⌘W）を足す。終了はアプリ名のメニューにあるので <paramref name="exclude"/> で外す。
    /// 開く直前に元のメニューの SubmenuOpened を送ってから作り直す（見出し・最近使ったファイルを今の状態にする）。
    /// </summary>
    /// <param name="close">ウィンドウを閉じる</param>
    /// <param name="source">写すウィンドウ内のファイルメニュー（null ならウィンドウを閉じるだけ）</param>
    /// <param name="exclude">写さない項目（終了など）</param>
    public static NativeMenuItem BuildFileMenu(Action close, MenuItem? source = null, IReadOnlySet<MenuItem>? exclude = null)
    {
        ArgumentNullException.ThrowIfNull(close);
        IReadOnlySet<MenuItem> skip = exclude ?? new HashSet<MenuItem>();
        var menu = new NativeMenu();
        void Build()
        {
            menu.Items.Clear();
            if (source is not null)
            {
                Fill(menu, source.Items, skip);
                if (menu.Items.Count > 0 && menu.Items[^1] is not NativeMenuItemSeparator)
                {
                    menu.Items.Add(new NativeMenuItemSeparator());
                }
            }

            var closeItem = new NativeMenuItem("ウィンドウを閉じる") { Gesture = new KeyGesture(Key.W, KeyModifiers.Meta) };
            closeItem.Click += (_, _) => close();
            menu.Items.Add(closeItem);
        }

        Build();
        if (source is not null)
        {
            menu.NeedsUpdate += (_, _) =>
            {
                source.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent, source));
                Build();
            };
        }

        return new NativeMenuItem("ファイル") { Menu = menu };
    }

    /// <summary>アプリを隠す（⌘H）。隠せる仕組みがなければ何もしない。</summary>
    /// <param name="enterBackground">アプリを背面へ回す処理（Mac では隠す。<see cref="EnterBackgroundOf"/> で得る）</param>
    /// <returns>隠せたら true</returns>
    public static bool HideApp(Func<bool>? enterBackground) => enterBackground?.Invoke() ?? false;

    /// <summary>アプリを背面へ回す処理（IActivatableLifetime.TryEnterBackground）。その仕組みがなければ null。</summary>
    [ExcludeFromCodeCoverage(Justification = "IActivatableLifetime は自前で実装できずヘッドレスにもないため、Mac 実機の手動テスト（⌘H で隠れる）で確かめる")]
    public static Func<bool>? EnterBackgroundOf(IActivatableLifetime? lifetime) => lifetime is null ? null : lifetime.TryEnterBackground;

    // 開いたときに中身を作るサブメニュー（Header だけで子が空のことがある）の目印
    private static bool IsSubmenuHost(MenuItem source) => source.Tag is SubmenuTag;

    private static void Fill(NativeMenu menu, IEnumerable<object?> items, IReadOnlySet<MenuItem> exclude)
    {
        foreach (object? entry in items)
        {
            if (entry is Separator)
            {
                // 先頭と続けての区切りは出さない（アプリ名のメニューへ移した項目の跡）
                if (menu.Items.Count > 0 && menu.Items[^1] is not NativeMenuItemSeparator)
                {
                    menu.Items.Add(new NativeMenuItemSeparator());
                }
            }
            else if (entry is MenuItem source && !exclude.Contains(source))
            {
                menu.Items.Add(MirrorItem(source, exclude));
            }
        }
    }

    [GeneratedRegex(@"\(_[^)]\)")]
    private static partial Regex AccessKeyInParens();

    [GeneratedRegex(@"(?<!_)_(?!_)")]
    private static partial Regex SingleUnderscore();
}

/// <summary>
/// 開いたときに中身を作るサブメニュー（今は子が空でもサブメニューにする）に付ける印（MenuItem.Tag）。
/// </summary>
internal sealed class SubmenuTag
{
    /// <summary>共通の印</summary>
    public static SubmenuTag Instance { get; } = new();
}
