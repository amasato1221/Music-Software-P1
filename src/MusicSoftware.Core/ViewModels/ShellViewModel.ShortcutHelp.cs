using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.Core.ViewModels;

/// <summary>
/// キーの案内（Issue #182）：「ヘルプ → キーの一覧」。
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>「キーの一覧を開く」のコマンドID</summary>
    internal const string KeyListId = "App.KeyList";

    /// <summary>キーの一覧を開く（ヘルプメニュー）</summary>
    public RelayCommand ShowKeyListCommand { get; private set; } = null!;

    /// <summary>キーの一覧の窓を開く要求（画面側が受け取って開く）</summary>
    public event EventHandler? KeyListRequested;

    /// <summary>
    /// キーの一覧の行（今の割り当て。表示中のモードとアプリ全体、<paramref name="allModes"/> ならすべてのモード）。
    /// </summary>
    public IReadOnlyList<ShortcutKeyRow> BuildKeyList(bool allModes) =>
        ShortcutKeyList.Build(_shortcuts, CurrentModeId, allModes);

    /// <summary>キーの一覧の下に出す、割り当てに使えないキー（鍵盤など）の説明。</summary>
    public IReadOnlyList<string> BuildReservedKeyNotes(bool allModes) =>
        ShortcutKeyList.ReservedNotes(ShortcutCatalog, CurrentModeId, allModes);

    private void InitializeShortcutHelpCommands()
    {
        ShowKeyListCommand = new RelayCommand(() => KeyListRequested?.Invoke(this, EventArgs.Empty));
    }
}
