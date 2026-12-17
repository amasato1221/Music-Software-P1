using MusicSoftware.Core.Help;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.Core.ViewModels;

/// <summary>
/// キーの案内（Issue #182）：「ヘルプ → キーの一覧」と、機能を名前で探す（Issue #191）：「ヘルプ → 機能を探す」。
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

    private IReadOnlyList<FeatureEntry>? _featureEntries;

    /// <summary>機能を探す（ヘルプメニュー、Ctrl+Shift+P）</summary>
    public RelayCommand ShowFeatureSearchCommand { get; private set; } = null!;

    /// <summary>「機能を探す」の窓を開く要求（画面側が <see cref="CreateFeatureSearch"/> で中身を作って開く）</summary>
    public event EventHandler? FeatureSearchRequested;

    /// <summary>機能の場所を示す要求（画面側が機能ツアーと同じ枠で1か所だけ囲む）。モードはもう切り替えてある</summary>
    public event EventHandler<TourStep>? FeatureLocateRequested;

    /// <summary>探せる機能の一覧（キー割り当ての操作＋キーのない機能。このアプリにあるモードの分だけ）</summary>
    public IReadOnlyList<FeatureEntry> FeatureEntries =>
        _featureEntries ??= FeatureSearch.Build(ShortcutCatalog, Modes.Select(m => m.Id).ToHashSet(StringComparer.Ordinal));

    /// <summary>「機能を探す」の窓の中身を作る（表示中のモードを先に、今のキーを添える）。</summary>
    public FeatureSearchViewModel CreateFeatureSearch() =>
        new(FeatureEntries, CurrentModeId, ShortcutCatalog.ScopeName, KeyTextOf);

    /// <summary>
    /// 選んだ機能を使う。操作（コマンドID あり）は、ほかのモードの操作ならそのモードへ切り替えてから実行する。
    /// キーのない機能は、そのモードへ切り替えて場所を示す（<see cref="FeatureLocateRequested"/>）。
    /// </summary>
    /// <returns>実行した・示したなら true（モードが処理しなかったなど、何も起きなければ false）</returns>
    public bool RunFeature(FeatureEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.CommandId is { } commandId)
        {
            if (entry.Scope != ModeIds.App && entry.Scope != CurrentModeId)
            {
                SwitchTo(entry.Scope);
            }

            return ExecuteShortcut(commandId);
        }

        if (entry.Location is { } location)
        {
            ApplyTourStep(location);
            FeatureLocateRequested?.Invoke(this, location);
            return true;
        }

        return false;
    }

    private void InitializeShortcutHelpCommands()
    {
        ShowKeyListCommand = new RelayCommand(() => KeyListRequested?.Invoke(this, EventArgs.Empty));
        ShowFeatureSearchCommand = new RelayCommand(() => FeatureSearchRequested?.Invoke(this, EventArgs.Empty));
    }
}
