using Avalonia.Input;
using Avalonia.Interactivity;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Shared.Avalonia.Input;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>キー割り当て画面（詳細設計書 2.9）。OK で true を返す。</summary>
public partial class KeyAssignWindow : DialogWindow
{
    /// <summary>注意書き（Mac では ⌘ が Ctrl の代わりになることを足す）</summary>
    internal const string Note = "MIDI のノートを操作に割り当てると、その音は演奏に使えなくなります。鍵盤（A～P、Z・X）とパッドのキーは変えられません。";

    /// <summary>Mac で足す注意書き</summary>
    internal const string MacNote = "Mac では ⌘（コマンド）キーが Ctrl の代わりになります。";

    private readonly ShortcutSettingsViewModel? _viewModel;
    private readonly OsKind _os;

    /// <summary>デザイナー用。</summary>
    public KeyAssignWindow()
        : this(null, OsInfo.Current)
    {
    }

    /// <summary>OS を指定して作成する（テスト用）。</summary>
    internal KeyAssignWindow(ShortcutSettingsViewModel? viewModel, OsKind os)
    {
        _viewModel = viewModel;
        _os = os;
        InitializeComponent();
        DataContext = viewModel;
        NoteText.Text = os == OsKind.MacOS ? Note + MacNote : Note;

        // 「キーを登録」の後に押したキーは、ボタンや入力欄より先に受け取る
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        Closing += (_, _) => _viewModel?.Close();
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (_viewModel is not { IsCapturingKey: true })
        {
            return;
        }

        e.Handled = _viewModel.SubmitKey(KeyMapping.ToKeyChord(e.Key, e.KeyModifiers, _os));
    }
}
