using System.Text.Json.Nodes;
using MusicSoftware.Core.DataStorage;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests.DataStorage;

public class DataStorageViewModelTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 9, 30, 5);

    /// <summary>答えを決めておけるダイアログ。</summary>
    private sealed class ScriptedDialogs : IDialogService
    {
        public bool ConfirmAnswer { get; set; } = true;
        public string? SavePath { get; set; }
        public IReadOnlyList<string> OpenPaths { get; set; } = Array.Empty<string>();
        public List<string> Confirms { get; } = new();
        public List<string> Errors { get; } = new();

        public IReadOnlyList<string> OpenFiles(string title, string filter, bool multiselect) => OpenPaths;

        public string? SaveFile(string title, string filter, string defaultFileName) => SavePath;

        public string? PickFolder(string title) => null;

        public bool Confirm(string title, string message)
        {
            Confirms.Add(message);
            return ConfirmAnswer;
        }

        public void ShowError(string title, string message) => Errors.Add(message);
    }

    /// <summary>あとで実行する画面のスレッド（数えている間の状態を確かめるため）。</summary>
    private sealed class QueuedDispatcher : IUiDispatcher
    {
        public Queue<Action> Actions { get; } = new();

        public void Post(Action action) => Actions.Enqueue(action);

        public bool CheckAccess() => true;

        public void RunAll()
        {
            while (Actions.Count > 0)
            {
                Actions.Dequeue()();
            }
        }
    }

    private sealed class Setup : IDisposable
    {
        public Setup()
        {
            Categories = new[]
            {
                new DataCategory("recordings", "録音", Temp.Sub("rec"), "録音です。", false),
                new DataCategory(DataCategories.Models, "AI モデル", Temp.Sub("models"), "モデルです。", true),
                new DataCategory(DataCategories.Logs, "ログ", Temp.Sub("logs"), "ログです。", true),
                new DataCategory(DataCategories.Settings, "設定", Temp.Sub("roaming"), "設定です。", false),
            };
            Pending = new PendingSettingsChange(Temp.Sub("roaming"), null, p =>
            {
                if (FailDelete)
                {
                    throw new IOException("使用中");
                }

                Directory.Delete(p, recursive: true);
            });
        }

        /// <summary>予約のフォルダを消せないようにする</summary>
        public bool FailDelete { get; set; }

        public TempFolder Temp { get; } = new();
        public IReadOnlyList<DataCategory> Categories { get; }
        public ScriptedDialogs Dialogs { get; } = new();
        public IUiDispatcher Dispatcher { get; set; } = new ImmediateDispatcher();
        public PendingSettingsChange Pending { get; }
        public RecordingLogger Logger { get; } = new();
        public List<string> Revealed { get; } = new();
        public Func<string, IReadOnlyCollection<string>, FolderUsage>? Measure { get; set; }
        public Func<string, Func<string, bool>?, CleanResult>? Clean { get; set; }
        public Func<string, long?> FreeSpace { get; set; } = _ => 1024L * 1024 * 1024 * 5;
        public Action<string> Reveal { get; set; } = _ => { };
        public Func<JsonObject?> ReadCurrent { get; set; } = () => (JsonObject)JsonNode.Parse("""{"app":{"bufferMs":80}}""")!;

        public DataStorageViewModel Create()
        {
            var services = new DataStorageServices
            {
                Categories = Categories,
                Dialogs = Dialogs,
                Dispatcher = Dispatcher,
                Pending = Pending,
                SettingsFolder = Temp.Sub("roaming"),
                AppVersion = "0.15.0",
                ReadCurrentSettings = ReadCurrent,
                Reveal = p =>
                {
                    Revealed.Add(p);
                    Reveal(p);
                },
                FreeSpace = FreeSpace,
                Now = () => Now,
                RunInBackground = a =>
                {
                    a();
                    return Task.CompletedTask;
                },
                Logger = Logger,
                Measure = Measure ?? ((folder, exclude) => FolderUsageCalculator.Measure(folder, exclude)),
                Clean = Clean ?? DataFolderCleaner.DeleteContents,
            };
            return new DataStorageViewModel(services);
        }

        public void Dispose() => Temp.Dispose();
    }

    [Fact]
    public void 開いた直後_計算中_削除は押せない_予約なし()
    {
        using var s = new Setup();
        DataStorageViewModel vm = s.Create();

        Assert.Equal(4, vm.Rows.Count);
        Assert.All(vm.Rows, r => Assert.Equal("計算中…", r.SizeText));
        Assert.Equal("録音", vm.Rows[0].Name);
        Assert.Equal(s.Temp.Sub("rec"), vm.Rows[0].Folder);
        Assert.Equal("録音です。", vm.Rows[0].Description);
        Assert.False(vm.Rows[0].CanDelete);
        Assert.True(vm.Rows[1].CanDelete);
        Assert.All(vm.Rows, r => Assert.False(r.DeleteCommand.CanExecute(null)));
        Assert.Null(vm.TotalText);
        Assert.Null(vm.PendingText);
        Assert.False(vm.HasPending);
        Assert.False(vm.CancelPendingCommand.CanExecute(null));
        Assert.True(vm.RefreshCommand.CanExecute(null));
    }

    [Fact]
    public async Task 数える_容量と合計と空き容量_ファイルがある取り直せる種類だけ削除できる()
    {
        using var s = new Setup();
        s.Temp.File(Path.Combine("rec", "a.wav"), 2048);
        s.Temp.File(Path.Combine("models", "m.onnx"), 1024);
        DataStorageViewModel vm = s.Create();

        await vm.RefreshAsync();

        Assert.Equal(new FolderUsage(true, 2048, 1), vm.Rows[0].Usage);
        Assert.Equal("2.0 KB（1 ファイル）", vm.Rows[0].SizeText);
        Assert.Equal("1.0 KB（1 ファイル）", vm.Rows[1].SizeText);
        Assert.Equal("なし", vm.Rows[2].SizeText);
        Assert.Equal("合計 3.0 KB", vm.TotalText);
        Assert.Equal("空き容量（録音などを置くドライブ）: 5.0 GB", vm.FreeSpaceText);
        Assert.False(vm.Rows[0].DeleteCommand.CanExecute(null)); // 取り直せない
        Assert.True(vm.Rows[1].DeleteCommand.CanExecute(null));
        Assert.False(vm.Rows[2].DeleteCommand.CanExecute(null)); // ファイルなし
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task 数えている間_もう一度数えない_押せない()
    {
        using var s = new Setup();
        var dispatcher = new QueuedDispatcher();
        s.Dispatcher = dispatcher;
        int measured = 0;
        s.Measure = (_, _) =>
        {
            measured++;
            return new FolderUsage(true, 1, 1);
        };
        DataStorageViewModel vm = s.Create();

        await vm.RefreshAsync();               // 結果は画面のスレッドに積まれたまま
        Assert.True(vm.IsBusy);
        Assert.False(vm.RefreshCommand.CanExecute(null));
        Assert.False(vm.Rows[1].DeleteCommand.CanExecute(null));
        await vm.RefreshAsync();               // 数えている間は何もしない
        dispatcher.RunAll();

        Assert.Equal(4, measured);
        Assert.False(vm.IsBusy);
        Assert.True(vm.Rows[1].DeleteCommand.CanExecute(null));
    }

    [Fact]
    public async Task 数えられない_空き容量が分からない_なしとして続ける()
    {
        using var s = new Setup();
        s.Measure = (folder, _) => folder.EndsWith("rec", StringComparison.Ordinal) ? throw new UnauthorizedAccessException() : FolderUsage.Missing;
        s.FreeSpace = _ => throw new IOException();
        DataStorageViewModel vm = s.Create();

        await vm.RefreshAsync();

        Assert.Equal("なし", vm.Rows[0].SizeText);
        Assert.Null(vm.FreeSpaceText);
        Assert.Contains(s.Logger.Messages, m => m.Contains("容量を数えられませんでした", StringComparison.Ordinal));
        Assert.Contains(s.Logger.Messages, m => m.Contains("空き容量を調べられませんでした", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 空き容量なし_表示しない()
    {
        using var s = new Setup();
        s.FreeSpace = _ => null;
        DataStorageViewModel vm = s.Create();

        await vm.RefreshAsync();

        Assert.Null(vm.FreeSpaceText);
    }

    [Fact]
    public async Task 裏の処理が失敗_それでも画面は計算中のままにしない()
    {
        using var s = new Setup();
        s.Measure = (_, _) => throw new InvalidOperationException("想定外");
        DataStorageViewModel vm = s.Create();

        await Assert.ThrowsAsync<InvalidOperationException>(vm.RefreshAsync);

        Assert.All(vm.Rows, r => Assert.Equal("なし", r.SizeText));
        Assert.Equal("合計 0 バイト", vm.TotalText);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public void フォルダを開く_なければ作ってから開く_開けなければ知らせる()
    {
        using var s = new Setup();
        DataStorageViewModel vm = s.Create();

        vm.Rows[0].OpenCommand.Execute(null);
        Assert.True(Directory.Exists(s.Temp.Sub("rec")));
        Assert.Equal(new[] { s.Temp.Sub("rec") }, s.Revealed);

        s.Reveal = _ => throw new IOException();
        vm.Rows[0].OpenCommand.Execute(null);
        Assert.Single(s.Dialogs.Errors);
        Assert.Contains(s.Temp.Sub("rec"), s.Dialogs.Errors[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task 削除_いいえなら消さない()
    {
        using var s = new Setup();
        string model = s.Temp.File(Path.Combine("models", "m.onnx"), 10);
        DataStorageViewModel vm = s.Create();
        await vm.RefreshAsync();
        s.Dialogs.ConfirmAnswer = false;

        vm.Rows[1].DeleteCommand.Execute(null);

        Assert.True(File.Exists(model));
        Assert.Contains("「AI モデル」（10 バイト（1 ファイル））を削除しますか？", s.Dialogs.Confirms[0], StringComparison.Ordinal);
        Assert.Null(vm.StatusText);
    }

    [Fact]
    public async Task 削除_消して空いた量を出し_数え直す()
    {
        using var s = new Setup();
        s.Temp.File(Path.Combine("models", "m.onnx"), 2048);
        DataStorageViewModel vm = s.Create();
        await vm.RefreshAsync();

        vm.Rows[1].DeleteCommand.Execute(null);

        Assert.Equal("「AI モデル」を削除しました（2.0 KB 空きました）。", vm.StatusText);
        Assert.Equal("なし", vm.Rows[1].SizeText);
    }

    [Fact]
    public async Task 削除_ログは今日の分を残し_消せないものがあれば件数を出す()
    {
        using var s = new Setup();
        string today = s.Temp.File(Path.Combine("logs", "20261215.log"), 10);
        string old = s.Temp.File(Path.Combine("logs", "20261201.log"), 10);
        Func<string, bool>? usedKeep = null;
        s.Clean = (folder, keep) =>
        {
            usedKeep = keep;
            CleanResult r = DataFolderCleaner.DeleteContents(folder, keep);
            return r with { Failed = 2 };
        };
        DataStorageViewModel vm = s.Create();
        await vm.RefreshAsync();

        vm.Rows[2].DeleteCommand.Execute(null);

        Assert.True(File.Exists(today));
        Assert.False(File.Exists(old));
        Assert.NotNull(usedKeep);
        Assert.Equal("「ログ」を削除しました（10 バイト 空きました）。使用中などで消せなかったファイルが 2 件あります。", vm.StatusText);
    }

    [Fact]
    public async Task 削除_AIモデルは残すものなし_失敗したら知らせる()
    {
        using var s = new Setup();
        s.Temp.File(Path.Combine("models", "m.onnx"), 10);
        var keeps = new List<Func<string, bool>?>();
        s.Clean = (_, keep) =>
        {
            keeps.Add(keep);
            throw new UnauthorizedAccessException();
        };
        DataStorageViewModel vm = s.Create();
        await vm.RefreshAsync();

        vm.Rows[1].DeleteCommand.Execute(null);

        Assert.Equal(new Func<string, bool>?[] { null }, keeps);
        Assert.StartsWith("「AI モデル」を削除できませんでした。\n\n原因：", Assert.Single(s.Dialogs.Errors));   // 原因と対処を足す（Issue #162）
        Assert.Null(vm.StatusText);
    }

    [Fact]
    public void 初期化_確認していいえなら予約しない_はいなら予約して取り消せる()
    {
        using var s = new Setup();
        DataStorageViewModel vm = s.Create();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        s.Dialogs.ConfirmAnswer = false;
        vm.ResetCommand.Execute(null);
        Assert.Equal(PendingSettingsKind.None, s.Pending.Pending);
        Assert.Equal(DataStorageViewModel.ResetConfirmMessage, s.Dialogs.Confirms[0]);

        s.Dialogs.ConfirmAnswer = true;
        vm.ResetCommand.Execute(null);
        Assert.Equal(PendingSettingsKind.Reset, s.Pending.Pending);
        Assert.Equal("次にアプリを起動したときに、設定を初期値に戻します。", vm.PendingText);
        Assert.True(vm.HasPending);
        Assert.True(vm.CancelPendingCommand.CanExecute(null));
        Assert.Equal("アプリを閉じて開き直すと、設定が初期値に戻ります。", vm.StatusText);
        Assert.Contains(nameof(vm.PendingText), changed);

        vm.CancelPendingCommand.Execute(null);
        Assert.Equal(PendingSettingsKind.None, s.Pending.Pending);
        Assert.Equal("次の起動での変更を取り消しました。", vm.StatusText);
        Assert.False(vm.HasPending);
    }

    [Fact]
    public void 初期化_予約できない_知らせる()
    {
        using var s = new Setup();
        Directory.CreateDirectory(s.Temp.Sub("roaming"));
        File.WriteAllText(Path.Combine(s.Temp.Sub("roaming"), "pending"), "ファイルなので予約のフォルダを作れない");
        DataStorageViewModel vm = s.Create();

        vm.ResetCommand.Execute(null);

        Assert.StartsWith("設定を初期値に戻す準備ができませんでした。\n\n原因：", Assert.Single(s.Dialogs.Errors));   // 原因と対処を足す（Issue #162）
        Assert.Null(vm.StatusText);
    }

    [Fact]
    public void 取り消せない_知らせる()
    {
        using var s = new Setup();
        DataStorageViewModel vm = s.Create();
        vm.ResetCommand.Execute(null);
        s.FailDelete = true;

        vm.CancelPendingCommand.Execute(null);

        Assert.Equal(new[] { "取り消せませんでした。" }, s.Dialogs.Errors);
        Assert.True(vm.HasPending);
    }

    [Fact]
    public void 書き出し_選ばなければ何もしない_選べば書き出す()
    {
        using var s = new Setup();
        s.Temp.File(Path.Combine("roaming", "presets", "synth", "a.json"));
        DataStorageViewModel vm = s.Create();

        vm.ExportCommand.Execute(null);
        Assert.Null(vm.StatusText);

        s.Dialogs.SavePath = s.Temp.Sub("out.zip");
        vm.ExportCommand.Execute(null);

        Assert.Equal("設定を書き出しました（音色・キット 1 ファイル）。別の PC では「設定を読み込む…」で読み込めます。", vm.StatusText);
        Assert.True(SettingsPackage.Inspect(s.Temp.Sub("out.zip")).HasSettings);
    }

    [Fact]
    public void 書き出し_書けない_知らせる()
    {
        using var s = new Setup();
        s.Dialogs.SavePath = Path.Combine(s.Temp.Sub("ない"), "out.zip");
        DataStorageViewModel vm = s.Create();

        vm.ExportCommand.Execute(null);

        Assert.StartsWith("設定を書き出せませんでした。\n\n原因：", Assert.Single(s.Dialogs.Errors));   // 原因と対処を足す（Issue #162）
    }

    [Fact]
    public void 読み込み_選ばなければ何もしない_いいえなら予約しない_はいなら予約()
    {
        using var s = new Setup();
        using var other = new TempFolder();
        string zip = s.Temp.Sub("in.zip");
        SettingsPackage.Export(other.Path, new JsonObject(), zip, "0.14.0", Now);
        DataStorageViewModel vm = s.Create();

        vm.ImportCommand.Execute(null);
        Assert.Empty(s.Dialogs.Confirms);

        s.Dialogs.OpenPaths = new[] { zip };
        s.Dialogs.ConfirmAnswer = false;
        vm.ImportCommand.Execute(null);
        Assert.Equal(PendingSettingsKind.None, s.Pending.Pending);
        Assert.Contains("2026/12/15 09:30（版 0.14.0）", s.Dialogs.Confirms[0], StringComparison.Ordinal);

        s.Dialogs.ConfirmAnswer = true;
        vm.ImportCommand.Execute(null);
        Assert.Equal(PendingSettingsKind.Import, s.Pending.Pending);
        Assert.Equal("次にアプリを起動したときに、読み込んだ設定を反映します。", vm.PendingText);
        Assert.Equal("アプリを閉じて開き直すと、読み込んだ設定になります。", vm.StatusText);
    }

    [Fact]
    public void 読み込み_このアプリのまとめでない_理由を出す()
    {
        using var s = new Setup();
        s.Dialogs.OpenPaths = new[] { s.Temp.File("bad.zip") };
        DataStorageViewModel vm = s.Create();

        vm.ImportCommand.Execute(null);

        Assert.Single(s.Dialogs.Errors);
        Assert.Contains("このアプリで書き出した設定のまとめ", s.Dialogs.Errors[0], StringComparison.Ordinal);
    }

    [Fact]
    public void 読み込み_予約のフォルダを消せない_知らせる()
    {
        using var s = new Setup();
        using var other = new TempFolder();
        string zip = s.Temp.Sub("in.zip");
        SettingsPackage.Export(other.Path, null, zip, "0.15.0", Now);
        s.Dialogs.OpenPaths = new[] { zip };
        DataStorageViewModel vm = s.Create();
        vm.ResetCommand.Execute(null);
        s.FailDelete = true;

        vm.ImportCommand.Execute(null);

        Assert.StartsWith("設定のまとめを読み込めませんでした。\n\n原因：", Assert.Single(s.Dialogs.Errors));   // 原因と対処を足す（Issue #162）
        Assert.Equal(PendingSettingsKind.Reset, s.Pending.Pending);
    }

    [Fact]
    public void 読み込む前の確認_日時が分からない_設定なし()
    {
        string text = DataStorageViewModel.DescribeImport(new SettingsPackageInfo("不明", null, false, 0));

        Assert.Contains("書き出した日時: 不明（版 不明）", text, StringComparison.Ordinal);
        Assert.Contains("設定: なし、音色・キット: 0 ファイル", text, StringComparison.Ordinal);
        Assert.Contains("設定: あり", DataStorageViewModel.DescribeImport(new SettingsPackageInfo("1", Now, true, 2)), StringComparison.Ordinal);
    }

    [Fact]
    public void 引数なし_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new DataStorageViewModel(null!));
    }
}
