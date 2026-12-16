using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Pitch;
using MusicSoftware.Core.Services;

namespace MusicSoftware.AudioEdit.Tests.Pitch;

/// <summary>音程ページ（PitchEditPage / PitchNoteViewModel / PitchAnalysis）のテスト。</summary>
public sealed class PitchEditPageTests
{
    private const int Rate = AudioClip.SampleRate;

    /// <summary>計算をその場で行う（テスト用）。</summary>
    private static Task<PitchAnalysis> Sync(Func<PitchAnalysis> work) => Task.FromResult(work());

    /// <summary>A4 を 0.5 秒（35 セント高め）、無音 0.1 秒、C5 を 0.5 秒（ちょうど）。</summary>
    private static AudioClip TwoNotes() => AudioClip.FromInterleaved(
        PitchLogicTests.Tone(1.1, t => t < 0.5 ? 69.35 : t < 0.6 ? double.NaN : 72), 1, Rate);

    private static async Task<PitchEditPage> LoadedPage()
    {
        var page = new PitchEditPage(Sync);
        await page.LoadAsync(TwoNotes());
        return page;
    }

    [Fact]
    public async Task 読込_音程を調べて帯にする()
    {
        var page = new PitchEditPage(Sync);
        Assert.Equal("音程", page.Title);
        Assert.False(page.HasPendingEdits);
        Assert.False(page.CorrectAllCommand.CanExecute(null));
        var changed = new List<string?>();
        page.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await page.LoadAsync(TwoNotes());

        Assert.Equal(2, page.Notes.Count);
        Assert.InRange(page.Notes[0].OriginalCenter, 69.3, 69.4);
        Assert.InRange(page.Notes[1].OriginalCenter, 71.95, 72.05);
        Assert.InRange(page.Notes[0].StartSeconds, 0, 0.05);
        Assert.InRange(page.Notes[1].StartSeconds, 0.58, 0.63);
        Assert.False(page.IsAnalyzing);
        Assert.StartsWith("2 個の音", page.StatusText);
        Assert.Equal(1.1, page.DurationSeconds, 3);
        Assert.NotNull(page.Track);
        Assert.Contains(nameof(PitchEditPage.CurveVersion), changed);
        Assert.True(page.CorrectAllCommand.CanExecute(null));
        Assert.False(page.ResetAllCommand.CanExecute(null));
        // 音域は最低 2 オクターブ
        Assert.True(page.HighestNote - page.LowestNote >= 24);
        Assert.InRange(page.LowestNote, 50, 69);
    }

    [Fact]
    public async Task 読込_閉じたときと音程のない音()
    {
        var page = await LoadedPage();
        await page.LoadAsync(null);
        Assert.Empty(page.Notes);
        Assert.Null(page.Track);
        Assert.Equal(0, page.DurationSeconds);
        Assert.False(page.IsAnalyzing);
        Assert.StartsWith("音声ファイルを開くと", page.StatusText);

        await page.LoadAsync(AudioClip.Silence(Rate / 2));
        Assert.Empty(page.Notes);
        Assert.StartsWith("音程のある音が見つかりませんでした", page.StatusText);
        Assert.Equal((57, 81), (page.LowestNote, page.HighestNote));   // 帯がないときの既定の音域
    }

    [Fact]
    public async Task 読込_調べている途中に別の音を開いたら古い結果は捨てる()
    {
        var pending = new List<TaskCompletionSource<PitchAnalysis>>();
        var works = new List<Func<PitchAnalysis>>();
        var page = new PitchEditPage(work =>
        {
            var tcs = new TaskCompletionSource<PitchAnalysis>();
            pending.Add(tcs);
            works.Add(work);
            return tcs.Task;
        });

        Task first = page.LoadAsync(TwoNotes());
        Assert.True(page.IsAnalyzing);
        Assert.Equal("音程を調べています…", page.StatusText);
        Task second = page.LoadAsync(AudioClip.Silence(Rate / 10));

        pending[0].SetResult(works[0]());     // 古い方が後から終わる
        await first;
        Assert.Empty(page.Notes);
        Assert.True(page.IsAnalyzing);

        pending[1].SetResult(works[1]());
        await second;
        Assert.False(page.IsAnalyzing);
        Assert.Empty(page.Notes);
    }

    [Fact]
    public async Task 読込_失敗したら説明を出す_古い失敗は無視()
    {
        var page = new PitchEditPage(_ => Task.FromException<PitchAnalysis>(new InvalidOperationException("壊れた")));
        await page.LoadAsync(TwoNotes());
        Assert.False(page.IsAnalyzing);
        Assert.Equal("音程を調べられませんでした", page.StatusText);   // 見分けられない失敗は英語の元の文を出さない

        var tcs = new TaskCompletionSource<PitchAnalysis>();
        var calls = 0;
        page = new PitchEditPage(work => calls++ == 0 ? tcs.Task : Task.FromResult(work()));
        Task first = page.LoadAsync(TwoNotes());
        await page.LoadAsync(TwoNotes());
        tcs.SetException(new InvalidOperationException("古い"));
        await first;
        Assert.Equal(2, page.Notes.Count);
        Assert.DoesNotContain("古い", page.StatusText);
    }

    [Fact]
    public async Task 読込_既定は計算用のスレッドで動き_Loadからも呼べる()
    {
        var page = new PitchEditPage();
        await page.LoadAsync(TwoNotes());
        Assert.Equal(2, page.Notes.Count);

        page.Load(null);   // IAudioEditPage の入口
        Assert.Empty(page.Notes);
    }

    [Fact]
    public void 解析_引数()
    {
        Assert.Throws<ArgumentNullException>(() => PitchAnalysis.Run(null!));
    }

    [Fact]
    public async Task 選択_帯を選ぶと強調され_ほかのページの帯は選べない()
    {
        var page = await LoadedPage();
        Assert.False(page.ShiftUpCommand.CanExecute(null));
        Assert.False(page.HasSelection);

        page.SelectedNote = page.Notes[0];
        Assert.True(page.Notes[0].IsSelected);
        Assert.True(page.HasSelection);
        Assert.True(page.ShiftUpCommand.CanExecute(null));

        page.SelectedNote = page.Notes[1];
        Assert.False(page.Notes[0].IsSelected);
        Assert.True(page.Notes[1].IsSelected);

        var other = await LoadedPage();
        page.SelectedNote = other.Notes[0];          // 別のページの帯は無視
        Assert.Same(page.Notes[1], page.SelectedNote);

        page.SelectedNote = page.Notes[1];           // 同じ帯をもう一度（変化なし）
        page.SelectedNote = null;
        Assert.False(page.Notes[1].IsSelected);
        Assert.False(page.ResetSelectedCommand.CanExecute(null));
        page.ShiftUpCommand.Execute(null);           // 選んでいないときは何もしない
        page.ShiftDownCommand.Execute(null);
        page.ResetSelectedCommand.Execute(null);
        Assert.False(page.HasPendingEdits);
    }

    [Fact]
    public async Task 編集_上下と元に戻す()
    {
        var page = await LoadedPage();
        PitchNoteViewModel note = page.Notes[0];
        page.SelectedNote = note;
        int version = page.CurveVersion;
        Assert.Equal("A4", note.TargetName);

        page.ShiftUpCommand.Execute(null);
        page.ShiftUpCommand.Execute(null);
        Assert.Equal(2, note.Shift);
        Assert.Equal("B4", note.TargetName);
        Assert.True(note.HasEdits);
        Assert.True(page.HasPendingEdits);
        Assert.True(page.ResetAllCommand.CanExecute(null));
        Assert.True(page.CurveVersion > version);

        page.ShiftDownCommand.Execute(null);
        Assert.Equal(1, note.Shift);

        page.ResetSelectedCommand.Execute(null);
        Assert.Equal(0, note.Shift);
        Assert.False(page.HasPendingEdits);
    }

    [Fact]
    public async Task 編集_すべて寄せる_すべて戻す()
    {
        var page = await LoadedPage();
        page.CorrectAllCommand.Execute(null);
        Assert.All(page.Notes, n => Assert.Equal(100, n.CorrectionPercent));
        Assert.Equal(69, page.Notes[0].EditedCenter, 6);
        page.ResetAllCommand.Execute(null);
        Assert.All(page.Notes, n => Assert.False(n.HasEdits));
    }

    [Fact]
    public async Task 編集_範囲外の値は収め_同じ値なら変化なし()
    {
        var page = await LoadedPage();
        PitchNoteViewModel note = page.Notes[0];
        var changed = new List<string?>();
        note.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        note.CorrectionPercent = 250;
        Assert.Equal(100, note.CorrectionPercent);
        note.VibratoPercent = -10;
        Assert.Equal(0, note.VibratoPercent);
        note.Shift = 100;
        Assert.Equal(24, note.Shift);

        int version = page.CurveVersion;
        changed.Clear();
        note.Shift = 30;                             // 収めると今と同じ値 → 編集は変わらないが表示を戻す通知は出す
        Assert.Equal(version, page.CurveVersion);
        Assert.Contains(nameof(PitchNoteViewModel.Shift), changed);
        Assert.DoesNotContain(nameof(PitchNoteViewModel.Edit), changed);
    }

    [Fact]
    public async Task 表示_元の音のずれ()
    {
        var page = await LoadedPage();
        Assert.Matches(@"^A4 \+3[3-7]セント$", page.Notes[0].OriginalText);

        // 低めの音は「-」が付く
        var low = new PitchEditPage(Sync);
        await low.LoadAsync(AudioClip.FromInterleaved(PitchLogicTests.Tone(0.5, _ => 68.8), 1, Rate));
        Assert.Matches(@"^A4 -(1[8-9]|2[0-2])セント$", low.Notes.Single().OriginalText);
    }

    [Fact]
    public async Task 表示_音域は大きく動かした帯も入る()
    {
        var page = await LoadedPage();
        page.Notes[1].Shift = 24;   // C7
        Assert.True(page.HighestNote >= 96 + 2);
        Assert.True(page.LowestNote <= 69 - 2);
    }

    [Fact]
    public async Task 表示_時刻から帯を探す_線の点()
    {
        var page = await LoadedPage();
        Assert.Same(page.Notes[0], page.NoteAt(0.2));
        Assert.Same(page.Notes[1], page.NoteAt(0.8));
        Assert.Null(page.NoteAt(0.55));
        Assert.Null(page.NoteAt(5));

        page.Notes[0].Shift = 1;
        var points = page.CurvePoints(page.Notes[0]);
        Assert.Equal(page.Notes[0].Edit.Segment.Length, points.Length);
        (double seconds, double original, double edited) = points[10];
        Assert.True(seconds > 0);
        Assert.Equal(original + 1, edited, 5);
        Assert.Throws<ArgumentNullException>(() => page.CurvePoints(null!));
    }

    [Fact]
    public async Task 変換_編集がなければ元のまま_あれば音程が変わる()
    {
        var page = new PitchEditPage(Sync);
        AudioClip empty = AudioClip.Silence(10);
        Assert.Same(empty, page.CreateRenderer()(empty));   // 調べる前

        AudioClip clip = TwoNotes();
        await page.LoadAsync(clip);
        Assert.Same(clip, page.CreateRenderer()(clip));     // 編集なし

        page.Notes[0].CorrectionPercent = 100;              // A4 +35 セント → A4
        page.Notes[1].Shift = -1;                           // C5 → B4
        Func<AudioClip, AudioClip> render = page.CreateRenderer();
        page.ResetAllCommand.Execute(null);                 // 写しを取った後の編集は影響しない
        AudioClip result = render(clip);

        PitchTrack track = PitchAnalyzer.Analyze(result.ToMono(), Rate);
        Assert.InRange(track[25], 68.95, 69.05);
        Assert.InRange(track[85], 70.95, 71.05);
    }
}
