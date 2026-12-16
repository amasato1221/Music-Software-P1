using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>パート分離の窓の「分離済みの曲」の一覧・開き直し・同じ曲の確認のテスト（Issue #174）。</summary>
public class StemResultsViewModelTests
{
    private static readonly string Save = SeparationFixture.SaveFolder;
    private static readonly string Out = Path.Combine(Save, "曲");
    private static readonly DateTime T1 = new(2026, 12, 14, 1, 0, 0, DateTimeKind.Utc);
    private static readonly FileStamp Stamp = new(1234, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));

    private static SeparationFixture Ready()
    {
        var f = new SeparationFixture();
        f.InstallModel();
        f.AddSong(SeparationFixture.Song, 300);
        f.Stamps[SeparationFixture.Song] = Stamp;
        return f;
    }

    /// <summary>前に分離した結果（本物の WAV と記録）を保存先に作る</summary>
    private static string AddResult(SeparationFixture f, string name, string? source, StemLayout layout = StemLayout.Four, DateTime? at = null)
    {
        string folder = Path.Combine(Save, name);
        f.Deps.CreateDirectory(folder);
        byte[] wav = SeparationFixture.MakeWav(SeparationFixture.MakeStereo(100));
        foreach (StemKind kind in StemLayouts.Spec(layout).Kinds)
        {
            f.Files[Path.Combine(folder, StemKinds.FileName(kind))] = wav;
        }

        if (source is not null)
        {
            new StemResultCatalog(f.Deps).Write(folder, source, layout, StemVocalMode.Auto, at ?? T1);
        }

        return folder;
    }

    // ───────────── 一覧 ─────────────

    [Fact]
    public void はじめに保存先の分離済みの曲を一覧にする()
    {
        var f = Ready();
        AddResult(f, "曲", SeparationFixture.Song);
        f.DirectoryTimes[Path.Combine(Save, "古い曲")] = DateTime.MinValue;
        AddResult(f, "古い曲", null);

        using var vm = f.CreateViewModel();

        Assert.True(vm.HasResults);
        Assert.Equal(2, vm.Results.Count);
        StemResultItem first = vm.Results[0];
        Assert.Equal("曲", first.SongName);
        Assert.Equal(Out, first.Folder);
        Assert.Equal("2026/12/14 01:00", first.DateText);
        Assert.Equal("4パート", first.StemCountText);
        Assert.Equal("曲（2026/12/14 01:00・4パート）", first.DisplayText);
        Assert.Equal(first.DisplayText, first.ToString());
        Assert.Equal("日付不明", vm.Results[1].DateText);
        Assert.Null(vm.SelectedResult);
        Assert.False(vm.OpenSelectedResultCommand.CanExecute(null));
    }

    [Fact]
    public void 分離済みの曲が無ければ一覧は空()
    {
        using var vm = Ready().CreateViewModel();
        Assert.False(vm.HasResults);
        Assert.Empty(vm.Results);
    }

    [Fact]
    public void 日付は表示の時間帯で出す()
    {
        var f = Ready();
        f.Time.Zone = TimeZoneInfo.CreateCustomTimeZone("JST", TimeSpan.FromHours(9), "JST", "JST");
        AddResult(f, "曲", SeparationFixture.Song);

        using var vm = f.CreateViewModel();

        Assert.Equal("2026/12/14 10:00", vm.Results[0].DateText);
    }

    [Fact]
    public void 探し直すと選んでいた曲は選んだまま_消えた曲は選択を外す()
    {
        var f = Ready();
        string a = AddResult(f, "A", SeparationFixture.Song);
        string b = AddResult(f, "B", null);
        using var vm = f.CreateViewModel();
        int changed = 0;
        vm.ResultsChanged += (_, _) => changed++;

        vm.SelectedResult = vm.Results.Single(r => r.Folder == b);
        vm.RefreshResults();
        Assert.Equal(b, vm.SelectedResult!.Folder);
        Assert.Equal(1, changed);

        foreach (StemKind kind in StemKinds.All)
        {
            f.Files.Remove(Path.Combine(b, StemKinds.FileName(kind)));
        }

        vm.RefreshResults();
        Assert.Null(vm.SelectedResult);
        Assert.Equal(a, vm.Results.Single().Folder);
        Assert.Equal(2, changed);
    }

    [Fact]
    public void 保存先を変えると一覧を探し直す_キャンセルなら変えない()
    {
        var f = Ready();
        AddResult(f, "曲", SeparationFixture.Song);
        using var vm = f.CreateViewModel();
        Assert.Single(vm.Results);

        f.Dialogs.FolderResult = null;
        vm.ChangeFolderCommand.Execute(null);
        Assert.Single(vm.Results);

        f.Dialogs.FolderResult = Path.Combine(SeparationFixture.Root, "別の保存先");
        vm.ChangeFolderCommand.Execute(null);
        Assert.Empty(vm.Results);
    }

    // ───────────── 選んで開く ─────────────

    [Fact]
    public void 選んだ曲を開くとパートを読み込む()
    {
        var f = Ready();
        AddResult(f, "曲", SeparationFixture.Song);
        using var vm = f.CreateViewModel();

        vm.SelectedResult = vm.Results[0];
        Assert.True(vm.OpenSelectedResultCommand.CanExecute(null));
        vm.OpenSelectedResultCommand.Execute(null);

        Assert.True(vm.HasStems);
        Assert.Equal(Out, vm.ResultFolder);
        Assert.Equal(4, vm.Stems.Count);
        Assert.Empty(f.OpenedModels);   // 分離はしない
    }

    [Fact]
    public void 選んだ曲のファイルが消えていたら知らせて探し直す()
    {
        var f = Ready();
        AddResult(f, "曲", SeparationFixture.Song);
        using var vm = f.CreateViewModel();
        vm.SelectedResult = vm.Results[0];
        foreach (StemKind kind in StemKinds.All)
        {
            f.Files.Remove(Path.Combine(Out, StemKinds.FileName(kind)));
        }

        vm.OpenSelectedResultCommand.Execute(null);

        Assert.False(vm.HasStems);
        Assert.Contains(f.Dialogs.Errors, e => e.Contains("「曲」の分離したファイルが見つかりません", StringComparison.Ordinal));
        Assert.Empty(vm.Results);
        Assert.Null(vm.SelectedResult);
    }

    [Fact]
    public async Task 処理中は選んだ曲を開けない()
    {
        var f = Ready();
        AddResult(f, "別の曲", Path.Combine(SeparationFixture.Root, "別の曲.mp3"));
        using var vm = f.CreateViewModel();
        vm.SelectedResult = vm.Results[0];
        var canOpen = new List<bool>();
        f.ModelFactory = _ => new FakeStemModel { OnRun = _ => canOpen.Add(vm.OpenSelectedResultCommand.CanExecute(null)) };
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.NotEmpty(canOpen);
        Assert.All(canOpen, Assert.False);
        Assert.True(vm.OpenSelectedResultCommand.CanExecute(null));   // 終われば開ける
    }

    // ───────────── 分離すると記録を書く ─────────────

    [Fact]
    public async Task 分離すると記録を書いて一覧に足し_同じ曲は分離済みになる()
    {
        var f = Ready();
        using var vm = f.CreateViewModel();
        Assert.False(vm.IsSeparated(SeparationFixture.Song));
        int changed = 0;
        vm.ResultsChanged += (_, _) => changed++;
        vm.SelectedLayout = vm.LayoutOptions.Single(o => o.Layout == StemLayout.Four);
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        StemResultRecord record = new StemResultCatalog(f.Deps).Read(Out)!;
        Assert.Equal(SeparationFixture.Song, record.SourcePath);
        Assert.Equal(Stamp.Length, record.SourceLength);
        Assert.Equal(StemLayout.Four, record.Layout);
        Assert.Equal(StemVocalMode.Auto, record.VocalMode);
        Assert.Equal(f.Time.Now.UtcDateTime, record.SeparatedAtUtc);
        Assert.Equal(Out, vm.Results.Single().Folder);
        Assert.Equal(1, changed);
        Assert.True(vm.IsSeparated(SeparationFixture.Song));
        Assert.True(vm.HasStems);
    }

    public static TheoryData<Exception> WriteErrors => new() { new IOException("書けない"), new UnauthorizedAccessException("権限") };

    [Theory]
    [MemberData(nameof(WriteErrors))]
    public async Task 記録を書けなくてもパートは使える(Exception error)
    {
        var f = Ready();
        string recordPath = Path.Combine(Out, StemResultCatalog.RecordFileName);
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);
        f.OpenWriteThrows = path => path == recordPath ? throw error : false;

        await vm.SeparateAsync();

        Assert.True(vm.HasStems);
        Assert.Contains(f.Logger.Messages, m => m.StartsWith("WARN パート分離の記録を書けませんでした", StringComparison.Ordinal));
        Assert.Null(vm.Results.Single().Entry.Record);   // 記録の無い結果として一覧に出る
        Assert.False(vm.IsSeparated(SeparationFixture.Song));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void 空の曲は分離済みではない(string? path)
    {
        var f = Ready();
        AddResult(f, "曲", SeparationFixture.Song);
        using var vm = f.CreateViewModel();
        Assert.False(vm.IsSeparated(path));
    }

    // ───────────── 同じ曲を分離しようとしたとき ─────────────

    /// <summary>
    /// 1回目の確認（開きますか）・2回目の確認（もう一度分離しますか）の組み合わせ。
    /// はい → 前の結果を開く（分離しない）、いいえ→はい → 分離する、いいえ→いいえ → 何もしない。
    /// </summary>
    [Theory]
    [InlineData(true, false, false, 1)]
    [InlineData(false, true, true, 2)]
    [InlineData(false, false, false, 2)]
    public async Task 同じ曲は開くかもう一度分離するか尋ねる(bool open, bool again, bool separated, int confirms)
    {
        var f = Ready();
        AddResult(f, "曲", SeparationFixture.Song);
        var answers = new Queue<bool>([open, again]);
        var dialogs = new AnsweringDialogs(f.Dialogs, answers);
        using var asked = new StemSeparationViewModel(ContextWith(f, dialogs), f.Deps, _ => { }, () => { }) { IsWindowOpen = true };
        asked.SetSource(SeparationFixture.Song);

        await asked.SeparateAsync();

        Assert.Equal(confirms, dialogs.Messages.Count);
        Assert.Contains("「曲」は 2026/12/14 01:00 に4パートで分離済みです。", dialogs.Messages[0]);
        if (confirms == 2)
        {
            Assert.StartsWith("もう一度分離しますか？", dialogs.Messages[1]);
        }

        Assert.Equal(separated, f.OpenedModels.Count > 0);
        Assert.Equal(open || separated, asked.HasStems);
        Assert.Equal(separated ? Path.Combine(Save, "曲 (2)") : open ? Path.Combine(Save, "曲") : null, asked.ResultFolder);
    }

    [Fact]
    public async Task 細かさが違えば尋ねずに分離する()
    {
        var f = Ready();
        f.InstallSixModel();
        AddResult(f, "曲", SeparationFixture.Song, StemLayout.Four);
        f.ModelFactory = _ => new FakeStemModel(stemCount: 6);
        using var vm = f.CreateViewModel();
        vm.SelectedLayout = vm.LayoutOptions.Single(o => o.Layout == StemLayout.Six);
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Equal(0, f.Dialogs.ConfirmCount);
        Assert.Equal(Path.Combine(Save, "曲 (2)"), vm.ResultFolder);
    }

    [Fact]
    public async Task 曲の中身が変わっていれば尋ねずに分離する()
    {
        var f = Ready();
        AddResult(f, "曲", SeparationFixture.Song);
        f.Stamps[SeparationFixture.Song] = Stamp with { Length = 9999 };
        using var vm = f.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Equal(0, f.Dialogs.ConfirmCount);
        Assert.NotEmpty(f.OpenedModels);
    }

    // ───────────── 一覧の1行 ─────────────

    [Fact]
    public void 一覧の1行の引数の誤り()
    {
        var entry = new StemResultEntry("f", "曲", T1, [], null);
        Assert.Throws<ArgumentNullException>(() => new StemResultItem(null!, TimeZoneInfo.Utc));
        Assert.Throws<ArgumentNullException>(() => new StemResultItem(entry, null!));
    }

    [Fact]
    public void 日付の表示_時刻の種類が未指定でもUTCとして扱う()
    {
        Assert.Equal("日付不明", StemResultItem.FormatDate(DateTime.MinValue, TimeZoneInfo.Utc));
        Assert.Equal("2026/12/14 01:00", StemResultItem.FormatDate(DateTime.SpecifyKind(T1, DateTimeKind.Unspecified), TimeZoneInfo.Utc));
    }

    private static MusicSoftware.Audio.Modes.ModeContext ContextWith(SeparationFixture f, MusicSoftware.Core.Services.IDialogService dialogs)
    {
        MusicSoftware.Audio.Modes.ModeContext c = f.Context;
        return new MusicSoftware.Audio.Modes.ModeContext
        {
            Dispatcher = c.Dispatcher,
            Dialogs = dialogs,
            Settings = c.Settings,
            Logger = c.Logger,
            Status = c.Status,
            Navigator = null!,
            AudioOutput = c.AudioOutput,
            AudioInput = null!,
            MidiInput = null!,
            SynthesizerFactory = null!,
            PlaylistSink = null!,
        };
    }

    /// <summary>確認に順番に答えるダイアログ（ほかは元の偽物へ回す）。</summary>
    private sealed class AnsweringDialogs(MusicSoftware.Player.Tests.Fakes.FakeDialogs inner, Queue<bool> answers) : MusicSoftware.Core.Services.IDialogService
    {
        public List<string> Messages { get; } = new();

        public IReadOnlyList<string> OpenFiles(string title, string filter, bool multiselect) => inner.OpenFiles(title, filter, multiselect);

        public string? SaveFile(string title, string filter, string defaultFileName) => inner.SaveFile(title, filter, defaultFileName);

        public string? PickFolder(string title) => inner.PickFolder(title);

        public bool Confirm(string title, string message)
        {
            Messages.Add(message);
            return answers.Dequeue();
        }

        public void ShowError(string title, string message) => inner.ShowError(title, message);
    }
}
