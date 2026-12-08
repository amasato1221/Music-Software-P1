using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>MIDI ノート番号の表示と、番号での打ち込みのテスト（U-Q-NN-xx）。</summary>
public sealed class NoteNumberInputTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    public void Dispose() => _vm?.Dispose();

    private static (long Start, long Length, int Note, int Velocity)[] Values(IEnumerable<NoteEvent> notes) =>
        notes.Select(n => (n.StartTick, n.LengthTicks, n.Note, n.Velocity)).ToArray();

    private static int[][] Steps(NoteNumberParseResult r) => r.Steps.Select(s => s.ToArray()).ToArray();

    // ───── 読み取り（NoteNumberInput.Parse） ─────

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ,、　")]
    public void U_Q_NN_01_空なら入力を促すエラー(string? text)
    {
        NoteNumberParseResult r = NoteNumberInput.Parse(text);
        Assert.False(r.IsValid);
        Assert.Empty(r.Steps);
        Assert.StartsWith("ノート番号を入力してください", r.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void U_Q_NN_02_空白と区切り文字で順に並べる_全角数字も読む()
    {
        NoteNumberParseResult r = NoteNumberInput.Parse(" 60  62,64、６５\t0\n127 ");
        Assert.True(r.IsValid);
        Assert.Null(r.Error);
        Assert.Equal(new[] { new[] { 60 }, new[] { 62 }, new[] { 64 }, new[] { 65 }, new[] { 0 }, new[] { 127 } }, Steps(r));
    }

    [Fact]
    public void U_Q_NN_03_プラスで和音_同じ番号は1つ_ハイフンは休み()
    {
        NoteNumberParseResult r = NoteNumberInput.Parse("60+64+67 - 62+62");
        Assert.True(r.IsValid);
        Assert.Equal(new[] { new[] { 60, 64, 67 }, Array.Empty<int>(), new[] { 62 } }, Steps(r));
    }

    [Theory]
    [InlineData("60 128", "128")]   // 範囲より上
    [InlineData("-1", "-1")]        // 符号付き（休みの - とは別）
    [InlineData("C4", "C4")]        // 数字でない
    [InlineData("60+", "60+")]      // + の後が空
    [InlineData("60+abc", "60+abc")]
    [InlineData("6.5", "6.5")]
    public void U_Q_NN_04_読めない番号があれば何も置かずエラー(string text, string bad)
    {
        NoteNumberParseResult r = NoteNumberInput.Parse(text);
        Assert.False(r.IsValid);
        Assert.Empty(r.Steps);
        Assert.Equal($"読めない番号：{bad}（0～127 の数字で入力）", r.Error);
    }

    [Fact]
    public void U_Q_NN_05_読めない番号が複数なら並べて知らせる()
    {
        NoteNumberParseResult r = NoteNumberInput.Parse("x 60 200");
        Assert.Equal("読めない番号：x、200（0～127 の数字で入力）", r.Error);
    }

    [Fact]
    public void U_Q_NN_06_休みだけでは置く音がないエラー()
    {
        NoteNumberParseResult r = NoteNumberInput.Parse("- -");
        Assert.False(r.IsValid);
        Assert.Equal("休み（-）だけでは置く音がありません。", r.Error);
    }

    // ───── ノートにする（NoteNumberInput.CreateNotes） ─────

    [Fact]
    public void U_Q_NN_07_開始位置から1つ分ずつ進めて置く_和音は同じ位置_休みは飛ばす()
    {
        IReadOnlyList<NoteEvent> notes = NoteNumberInput.CreateNotes(NoteNumberInput.Parse("60 - 64+67").Steps, 960, 120, 90);
        Assert.Equal(new[] { (960L, 120L, 60, 90), (1200L, 120L, 64, 90), (1200L, 120L, 67, 90) }, Values(notes));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(200, 127)]
    [InlineData(64, 64)]
    public void U_Q_NN_08_強さは1から127に収める(int velocity, int expected)
    {
        NoteEvent n = Assert.Single(NoteNumberInput.CreateNotes(new[] { new[] { 60 } }, 0, 120, velocity));
        Assert.Equal(expected, n.Velocity);
    }

    [Fact]
    public void U_Q_NN_09_引数の誤りは例外()
    {
        int[][] steps = { new[] { 60 } };
        Assert.Throws<ArgumentNullException>(() => NoteNumberInput.CreateNotes(null!, 0, 120, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => NoteNumberInput.CreateNotes(steps, -1, 120, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => NoteNumberInput.CreateNotes(steps, 0, 0, 100));
    }

    // ───── 画面（SequencerViewModel） ─────

    [Fact]
    public void U_Q_NN_10_再生位置をグリッドで切り捨てた所から置き_置いた分だけ進める_1回で元に戻せる()
    {
        Vm.SelectedGrid = Quantizer.Grids.First(g => g.Ticks == 240);
        Vm.Seek(250);
        Vm.NoteNumberText = "60 62+65 -";
        Assert.True(Vm.InputNoteNumbers());

        Assert.Null(Vm.NoteNumberError);
        Assert.Equal(
            new[] { (240L, 240L, 60, 100), (480L, 240L, 62, 100), (480L, 240L, 65, 100) },
            Values(Vm.Document.SelectedTrack!.Notes.OrderBy(n => n.StartTick).ThenBy(n => n.Note)));
        Assert.Equal(240 + (3 * 240), Vm.PositionTick);
        Assert.Equal("3 個の音を入力しました。", _env.Status.Messages[^1]);
        Assert.Equal("ノート番号の入力", Vm.Document.History.UndoName);

        Vm.Undo();
        Assert.Empty(Vm.Document.SelectedTrack!.Notes);
    }

    [Fact]
    public void U_Q_NN_11_置ける音の制限があっても置く()
    {
        Vm.PlacementLimit = Vm.PlacementLimits.First(p => p.Key != Vm.PlacementLimit).Key;
        Vm.NoteNumberText = "61";
        Assert.True(Vm.InputNoteNumbers());
        Assert.Single(Vm.Document.SelectedTrack!.Notes);
    }

    [Fact]
    public void U_Q_NN_12_読めないときは何も置かずエラーを出し_次に読めたら消す()
    {
        Vm.NoteNumberText = "abc";
        Assert.False(Vm.InputNoteNumbers());
        Assert.Equal("読めない番号：abc（0～127 の数字で入力）", Vm.NoteNumberError);
        Assert.Equal(Vm.NoteNumberError, _env.Status.Messages[^1]);
        Assert.Empty(Vm.Document.SelectedTrack!.Notes);
        Assert.Equal(0, Vm.PositionTick);

        Vm.NoteNumberText = null!;
        Assert.Equal(string.Empty, Vm.NoteNumberText);
        Vm.NoteNumberText = "60";
        Vm.InputNoteNumbersCommand.Execute(null);
        Assert.Null(Vm.NoteNumberError);
        Assert.Single(Vm.Document.SelectedTrack!.Notes);
    }

    [Fact]
    public void U_Q_NN_13_トラックがなければ何もしない()
    {
        Vm.Document.Load(new SequencerProject(), null);
        Vm.NoteNumberText = "abc";
        Assert.False(Vm.InputNoteNumbers());
        Assert.Null(Vm.NoteNumberError); // 読む前に止める
    }

    [Fact]
    public void U_Q_NN_14_番号の表示は初期オフ_切り替えると設定に保存して再描画_同じ値なら何もしない()
    {
        Assert.False(Vm.ShowNoteNumbers);
        int invalidated = 0;
        var changed = new List<string?>();
        Vm.PianoRoll.Invalidated += (_, _) => invalidated++;
        Vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Vm.ShowNoteNumbers = true;
        Assert.True(Vm.ShowNoteNumbers);
        Assert.Equal(1, invalidated);
        Assert.Contains(nameof(SequencerViewModel.ShowNoteNumbers), changed);

        Vm.ShowNoteNumbers = true;
        Assert.Equal(1, invalidated);

        Vm.SaveSettings();
        var saved = (SequencerSettings)_env.Settings.Values[Core.Modes.ModeIds.Sequencer];
        Assert.True(saved.ShowNoteNumbers);

        // 保存した設定で作り直すと引き継ぐ
        using var again = new SequencerViewModel(_env.CreateContext());
        Assert.True(again.ShowNoteNumbers);
    }
}
