using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>
/// 閉じるときの保存確認（Issue #111）。3択・まとめての確認（UnsavedChangesPrompt）、
/// IDialogService の既定の実装、シェルの終了確認のつなぎ方を確かめる。
/// 条件の組み合わせは docs/tests/保存確認_テスト仕様書.md を参照。
/// </summary>
public class UnsavedChangesTests
{
    private readonly List<string> _shown = new();

    // ───── 3択の答えを一覧の答えにする ─────

    [Fact]
    public void 一覧の答え_保存は選んだもの_保存しないは空_キャンセルはnull()
    {
        int[] checkedItems = { 0, 2 };
        Assert.Equal(checkedItems, UnsavedChangesPrompt.ToSelection(SaveChoice.Save, checkedItems));
        Assert.Empty(UnsavedChangesPrompt.ToSelection(SaveChoice.DontSave, checkedItems)!);
        Assert.Null(UnsavedChangesPrompt.ToSelection(SaveChoice.Cancel, checkedItems));
        Assert.Throws<ArgumentNullException>(() => UnsavedChangesPrompt.ToSelection(SaveChoice.Save, null!));
    }

    [Fact]
    public void 名前とメッセージ()
    {
        var mode = new UnsavedMode("sequencer", "無題");
        Assert.Equal("名前sequencer：無題", UnsavedChangesPrompt.ItemName(mode, "無題"));
        Assert.Equal("「曲A」への変更を保存しますか？\n保存しないと変更は失われます。", UnsavedChangesPrompt.SingleMessage("曲A"));
        Assert.Throws<ArgumentNullException>(() => UnsavedChangesPrompt.ItemName(null!, "無題"));
    }

    // ───── IDialogService の既定の実装（3択を出せない実装向け）─────

    [Theory]
    [InlineData(true, SaveChoice.DontSave)]
    [InlineData(false, SaveChoice.Cancel)]
    public void 既定の3択は確認のはいを保存しない_いいえをキャンセルとみなす(bool yes, SaveChoice expected)
    {
        IDialogService dialogs = new ConfirmOnlyDialogs(yes);
        Assert.Equal(expected, dialogs.AskSave("t", "m"));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void 既定の一覧は確認のはいを保存せずに閉じる_いいえをキャンセルとみなす(bool yes, bool isNull)
    {
        IDialogService dialogs = new ConfirmOnlyDialogs(yes);
        IReadOnlyList<int>? result = dialogs.AskSaveMany("t", "m", new[] { "a", "b" });
        Assert.Equal(isNull, result is null);
        if (!isNull)
        {
            Assert.Empty(result!);
        }
    }

    // ───── まとめての確認 ─────

    [Fact]
    public async Task 引数がnullなら例外()
    {
        var dialogs = new SaveDialogs();
        await Assert.ThrowsAsync<ArgumentNullException>(() => UnsavedChangesPrompt.ConfirmAsync(null!, dialogs, Show));
        await Assert.ThrowsAsync<ArgumentNullException>(() => UnsavedChangesPrompt.ConfirmAsync(Array.Empty<IModeModule>(), null!, Show));
        await Assert.ThrowsAsync<ArgumentNullException>(() => UnsavedChangesPrompt.ConfirmAsync(Array.Empty<IModeModule>(), dialogs, null!));
    }

    /// <summary>未保存かの判定（実装していない／実装して変更なし）はどちらも聞かずに閉じてよい。</summary>
    [Fact]
    public async Task 未保存がなければ聞かずにtrue()
    {
        var dialogs = new SaveDialogs();
        var modes = new IModeModule[] { new FakeMode("player", 10), new UnsavedMode("sequencer", null) };
        Assert.True(await UnsavedChangesPrompt.ConfirmAsync(modes, dialogs, Show));
        Assert.Empty(dialogs.Questions);
        Assert.Empty(_shown);
    }

    /// <summary>未保存が1つ：答え×保存の成否（表 B）。</summary>
    [Theory]
    [InlineData(SaveChoice.Cancel, true, false, false)]
    [InlineData(SaveChoice.DontSave, true, true, false)]
    [InlineData(SaveChoice.Save, true, true, true)]
    [InlineData(SaveChoice.Save, false, false, true)]
    public async Task 未保存が1つなら3択(SaveChoice choice, bool saveSucceeds, bool expected, bool triedToSave)
    {
        var dialogs = new SaveDialogs { Choice = choice };
        var seq = new UnsavedMode("sequencer", "曲A") { SaveResult = saveSucceeds };
        var modes = new IModeModule[] { new FakeMode("player", 10), new UnsavedMode("sampler", null), seq };

        Assert.Equal(expected, await UnsavedChangesPrompt.ConfirmAsync(modes, dialogs, Show));
        Assert.Equal(("名前sequencer", UnsavedChangesPrompt.SingleMessage("曲A")), Assert.Single(dialogs.Questions));
        Assert.Equal(triedToSave ? 1 : 0, seq.SaveCount);
        Assert.Equal("sequencer", _shown[0]); // 聞く前にそのモードを表に出す
        Assert.Null(dialogs.ManyItems);
    }

    [Fact]
    public async Task 未保存が2つ以上なら一覧で1回だけ聞く_キャンセルなら保存しない()
    {
        var dialogs = new SaveDialogs { Selection = null };
        UnsavedMode a = new("sequencer", "無題"), b = new("sampler", "ドラム");
        Assert.False(await UnsavedChangesPrompt.ConfirmAsync(new IModeModule[] { a, b }, dialogs, Show));
        Assert.Equal(new[] { "名前sequencer：無題", "名前sampler：ドラム" }, dialogs.ManyItems);
        Assert.Equal(UnsavedChangesPrompt.Title, dialogs.ManyTitle);
        Assert.Empty(dialogs.Questions);
        Assert.Equal(0, a.SaveCount + b.SaveCount);
        Assert.Empty(_shown);
    }

    [Fact]
    public async Task 一覧で保存せずに閉じる()
    {
        var dialogs = new SaveDialogs { Selection = Array.Empty<int>() };
        UnsavedMode a = new("sequencer", "無題"), b = new("sampler", "ドラム");
        Assert.True(await UnsavedChangesPrompt.ConfirmAsync(new IModeModule[] { a, b }, dialogs, Show));
        Assert.Equal(0, a.SaveCount + b.SaveCount);
    }

    [Fact]
    public async Task 一覧で選んだものだけを順に保存する()
    {
        var order = new List<string>();
        UnsavedMode a = new("sequencer", "無題", order), b = new("sampler", "ドラム", order), c = new("audioedit", "a.wav", order);
        var dialogs = new SaveDialogs { Selection = new[] { 2, 0 } };
        Assert.True(await UnsavedChangesPrompt.ConfirmAsync(new IModeModule[] { a, b, c }, dialogs, Show));
        Assert.Equal(new[] { "sequencer", "audioedit" }, order);
        Assert.Equal(new[] { "sequencer", "audioedit" }, _shown);
        Assert.Equal(0, b.SaveCount);
    }

    [Fact]
    public async Task 一覧で保存に失敗したらそこで止めて閉じない()
    {
        UnsavedMode a = new("sequencer", "無題") { SaveResult = false }, b = new("sampler", "ドラム");
        var dialogs = new SaveDialogs { Selection = new[] { 0, 1 } };
        Assert.False(await UnsavedChangesPrompt.ConfirmAsync(new IModeModule[] { a, b }, dialogs, Show));
        Assert.Equal(1, a.SaveCount);
        Assert.Equal(0, b.SaveCount);
        Assert.Equal("sequencer", _shown[^1]);
    }

    /// <summary>番号の範囲の判定「0 以上 かつ 件数未満」（表 C）。範囲外・重複は無視する。</summary>
    [Fact]
    public async Task 範囲外と重複の番号は無視する()
    {
        UnsavedMode a = new("sequencer", "無題"), b = new("sampler", "ドラム");
        var dialogs = new SaveDialogs { Selection = new[] { -1, 2, 1, 1 } };
        Assert.True(await UnsavedChangesPrompt.ConfirmAsync(new IModeModule[] { a, b }, dialogs, Show));
        Assert.Equal(0, a.SaveCount);
        Assert.Equal(1, b.SaveCount);
    }

    // ───── シェルの終了確認 ─────

    /// <summary>ダイアログを渡さないときは、未保存のモードも含めて各モードの CanCloseAsync で確認する（従来どおり）。</summary>
    [Fact]
    public async Task シェル_ダイアログなしなら各モードが確認する()
    {
        var seq = new UnsavedMode("sequencer", "無題") { CanClose = false };
        ShellViewModel shell = CreateShell(new FakeMode("player", 10), seq);
        Assert.False(await shell.CanCloseAsync());
        Assert.Equal(1, seq.CanCloseCount);
        Assert.Equal("sequencer", shell.CurrentModeId);
    }

    /// <summary>ダイアログを渡すと、未保存はまとめて確認し、そのモードの CanCloseAsync は呼ばない（表 D）。</summary>
    [Fact]
    public async Task シェル_まとめて確認したモードは個別に聞かない_ほかのモードには聞く()
    {
        var player = new FakeMode("player", 10);
        var seq = new UnsavedMode("sequencer", "無題") { CanClose = false };
        ShellViewModel shell = CreateShell(player, seq);
        var dialogs = new SaveDialogs { Choice = SaveChoice.DontSave };
        Assert.True(await shell.CanCloseAsync(dialogs));
        Assert.Equal(0, seq.CanCloseCount);
        Assert.Single(dialogs.Questions);

        // 未保存でないモードの拒否（録音中など）はこれまでどおり
        player.CanClose = false;
        Assert.False(await shell.CanCloseAsync(dialogs));
        Assert.Equal("player", shell.CurrentModeId);
    }

    [Fact]
    public async Task シェル_まとめての確認でキャンセルなら閉じずにそのモードへ()
    {
        var player = new FakeMode("player", 10);
        var seq = new UnsavedMode("sequencer", "無題");
        ShellViewModel shell = CreateShell(player, seq);
        Assert.False(await shell.CanCloseAsync(new SaveDialogs { Choice = SaveChoice.Cancel }));
        Assert.Equal("sequencer", shell.CurrentModeId);
        Assert.Equal(0, seq.CanCloseCount);
    }

    private static ShellViewModel CreateShell(params IModeModule[] modes)
    {
        var shell = new ShellViewModel(modes, new MemorySettingsStore(), new UpdateCoordinator(new FakeUpdateClient()), new ImmediateDispatcher(), new RecordingLogger(), "0.1.0");
        shell.Initialize();
        return shell;
    }

    private void Show(string id) => _shown.Add(id);

    /// <summary>保存していない変更を持つモード。</summary>
    private sealed class UnsavedMode(string id, string? unsavedName, List<string>? saveOrder = null) : IModeModule, IUnsavedChangesMode
    {
        public string Id => id;
        public string DisplayName => "名前" + id;
        public string Description => string.Empty;
        public int Order => id.Length;
        public bool IsAvailable => true;
        public object ViewModel { get; } = new object();
        public string? UnsavedName => unsavedName;
        public bool SaveResult { get; init; } = true;
        public bool CanClose { get; init; } = true;
        public int SaveCount { get; private set; }
        public int CanCloseCount { get; private set; }

        public Task<bool> SaveChangesAsync()
        {
            SaveCount++;
            saveOrder?.Add(id);
            return Task.FromResult(SaveResult);
        }

        public Task<bool> CanCloseAsync()
        {
            CanCloseCount++;
            return Task.FromResult(CanClose);
        }

        public void OnActivated() { }
        public void OnDeactivated() { }
        public bool HandleKey(KeyInput key) => false;
        public void SaveState() { }
        public void Dispose() { }
    }

    /// <summary>3択・一覧の答えを決められるダイアログ。</summary>
    private sealed class SaveDialogs : IDialogService
    {
        public SaveChoice Choice { get; init; } = SaveChoice.Cancel;
        public IReadOnlyList<int>? Selection { get; init; }
        public List<(string Title, string Message)> Questions { get; } = new();
        public IReadOnlyList<string>? ManyItems { get; private set; }
        public string? ManyTitle { get; private set; }

        public IReadOnlyList<string> OpenFiles(string title, string filter, bool multiselect) => Array.Empty<string>();
        public string? SaveFile(string title, string filter, string defaultFileName) => null;
        public string? PickFolder(string title) => null;
        public bool Confirm(string title, string message) => throw new InvalidOperationException("2択は使わない");
        public void ShowError(string title, string message) { }

        public SaveChoice AskSave(string title, string message)
        {
            Questions.Add((title, message));
            return Choice;
        }

        public IReadOnlyList<int>? AskSaveMany(string title, string message, IReadOnlyList<string> items)
        {
            ManyTitle = title;
            ManyItems = items;
            return Selection;
        }
    }

    /// <summary>はい／いいえしか出せないダイアログ（既定の実装を使う）。</summary>
    private sealed class ConfirmOnlyDialogs(bool yes) : IDialogService
    {
        public IReadOnlyList<string> OpenFiles(string title, string filter, bool multiselect) => Array.Empty<string>();
        public string? SaveFile(string title, string filter, string defaultFileName) => null;
        public string? PickFolder(string title) => null;
        public bool Confirm(string title, string message) => yes;
        public void ShowError(string title, string message) { }
    }
}
