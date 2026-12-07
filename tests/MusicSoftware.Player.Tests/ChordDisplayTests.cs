using MusicSoftware.Audio.Music;
using MusicSoftware.Core.Modes;
using MusicSoftware.Player.Chords;
using MusicSoftware.Player.Tests.Fakes;

namespace MusicSoftware.Player.Tests;

/// <summary>ChordVocabulary と、PlayerViewModel のコード表示のテスト。</summary>
public class ChordDisplayTests
{
    private readonly PlayerFixture _f = new();

    private static TimeSpan S(double s) => TimeSpan.FromSeconds(s);

    private static ChordCandidate Cand(string name)
    {
        ChordSymbol symbol = ChordSymbol.Parse(name);
        return new ChordCandidate(symbol.Name, symbol.Root, symbol.PitchClasses, symbol);
    }

    /// <summary>0～10秒 C、10～20秒 コードなし、20～40秒 Am、40～50秒 G7。曲の長さは 100 秒（FakeEngine の既定）。</summary>
    private static ChordTimeline Song() => new(
    [
        new ChordSegment(S(0), S(10), Cand("C")),
        new ChordSegment(S(10), S(20), null),
        new ChordSegment(S(20), S(40), Cand("Am")),
        new ChordSegment(S(40), S(50), Cand("G7")),
    ]);

    // ── ChordVocabulary ──

    [Fact]
    public void 語彙_8種類_12の根音()
    {
        Assert.Equal(8, ChordVocabulary.Types.Count);
        IReadOnlyList<ChordCandidate> all = ChordVocabulary.Build();
        Assert.Equal(96, all.Count);
        Assert.Equal("C", all[0].Name);
        Assert.Equal("Bm", all[23].Name);
        Assert.IsType<ChordSymbol>(all[0].Source);
        Assert.Equal(12, ChordVocabulary.Build([ChordTypes.Power]).Count);
    }

    [Theory]
    [InlineData(null, 0, "N.C.")]
    [InlineData("C", 0, "C")]
    [InlineData("C", 2, "D")]
    [InlineData("Am7", -2, "Gm7")]
    [InlineData("B", 1, "C")]        // 一周して C へ
    [InlineData("Fdim", 12, "Fdim")]
    public void 表示名と移調(string? chord, int semitones, string expected) =>
        Assert.Equal(expected, ChordVocabulary.DisplayName(chord is null ? null : Cand(chord), semitones));

    [Fact]
    public void 表示名_元の情報がない候補は移調しない() =>
        Assert.Equal("X", ChordVocabulary.DisplayName(new ChordCandidate("X", 0, [0, 4, 7]), 3));

    [Theory]
    [InlineData(new[] { 55, 59, 62, 65 }, "G7")]
    [InlineData(new[] { 60, 64, 67, 71 }, "CM7")]
    [InlineData(new[] { 57, 60, 64, 67 }, "Am7")]
    [InlineData(new[] { 62, 67, 69 }, "Dsus4")]
    [InlineData(new[] { 59, 62, 65 }, "Bdim")]
    [InlineData(new[] { 64, 67, 71 }, "Em")]
    public void 語彙で和音を当てる(int[] notes, string expected)
    {
        var recognizer = new ChordRecognizer(ChordVocabulary.Build());
        float[] chroma = new ChromaExtractor(48000).Compute(ChordsTests.ChordSamples(notes, 0.2), out double rms);
        Assert.Equal(expected, recognizer.Candidates[recognizer.Recognize(chroma, rms)].Name);
    }

    [Fact]
    public void 語彙_augは根音を決められない_種類だけ当たる()
    {
        // C・E・G# は等間隔のため、Caug・Eaug・G#aug のどれも同じ構成音になる
        var recognizer = new ChordRecognizer(ChordVocabulary.Build());
        float[] chroma = new ChromaExtractor(48000).Compute(ChordsTests.ChordSamples([60, 64, 68], 0.2), out double rms);
        string name = recognizer.Candidates[recognizer.Recognize(chroma, rms)].Name;
        Assert.Contains(name, new[] { "Caug", "Eaug", "G#aug" });
    }

    // ── PlayerViewModel ──

    [Fact]
    public void 再生すると解析し_今と次のコードと帯を表示()
    {
        _f.Chords.Result = Song();
        PlayerViewModel vm = _f.CreateWithTracks(1);
        Assert.True(vm.ShowChords);
        vm.PlayPause();

        Assert.Equal([TestPaths.Song(0)], _f.Chords.Paths);
        Assert.Same(_f.Chords.Result, vm.Chords);
        Assert.Equal(string.Empty, vm.ChordStatusText);
        Assert.Equal(
            [new ChordLaneItem(0, 0.1, "C"), new ChordLaneItem(0.2, 0.4, "Am"), new ChordLaneItem(0.4, 0.5, "G7")],
            vm.ChordLane);   // コードなしの区間は帯に出さない
        Assert.Equal("C", vm.CurrentChordText);
        Assert.Equal("Am", vm.NextChordText);

        _f.Engine.Position = S(15);
        vm.Tick();
        Assert.Equal("N.C.", vm.CurrentChordText);
        Assert.Equal("Am", vm.NextChordText);

        _f.Engine.Position = S(45);
        vm.Tick();
        Assert.Equal("G7", vm.CurrentChordText);
        Assert.Equal(string.Empty, vm.NextChordText);

        _f.Engine.Position = S(60);   // 解析した範囲の外
        vm.Tick();
        Assert.Equal(string.Empty, vm.CurrentChordText);
    }

    [Fact]
    public void キーを変えるとコード名も移調()
    {
        _f.Chords.Result = Song();
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayPause();
        vm.PitchSemitones = 2;
        Assert.Equal("D", vm.CurrentChordText);
        Assert.Equal("Bm", vm.NextChordText);
        Assert.Equal("A7", vm.ChordLane[2].Name);
    }

    [Fact]
    public void 曲の長さが0_帯は空()
    {
        _f.Chords.Result = Song();
        _f.Engine.Duration = TimeSpan.Zero;
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayPause();
        Assert.Empty(vm.ChordLane);
        Assert.Equal("C", vm.CurrentChordText);
    }

    [Fact]
    public void 解析できない_メッセージとログ()
    {
        _f.Chords.Throw = new InvalidDataException("壊れている");
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayPause();
        Assert.Equal("コードを解析できませんでした", vm.ChordStatusText);
        Assert.Contains(_f.Logger.Messages, m => m.StartsWith("WARN コードを解析できませんでした", StringComparison.Ordinal));
        Assert.Empty(vm.ChordLane);
    }

    [Fact]
    public void 解析が中断された_何も変えない()
    {
        _f.Chords.Throw = new OperationCanceledException();
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayPause();
        Assert.Equal("コードを解析しています…", vm.ChordStatusText);
        Assert.Same(ChordTimeline.Empty, vm.Chords);
    }

    [Fact]
    public void 解析中に別の曲へ_古い結果と古いエラーは使わない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        _f.Dispatcher.Immediate = false;

        _f.Chords.Result = Song();
        vm.PlayTrack(vm.Tracks[0]);            // 結果は届く前
        _f.Chords.Result = ChordTimeline.Empty;
        _f.Chords.Throw = new IOException("x");
        vm.PlayTrack(vm.Tracks[1]);            // エラーも届く前
        _f.Chords.Throw = null;
        vm.PlayTrack(vm.Tracks[2]);
        _f.Dispatcher.RunPending();

        Assert.Same(ChordTimeline.Empty, vm.Chords);
        Assert.Equal(string.Empty, vm.ChordStatusText);
    }

    /// <summary>ShowChords の条件 A=オンにした、B=曲を読み込み済み の複数条件網羅。</summary>
    [Fact]
    public void 表示の切替_複数条件網羅()
    {
        _f.Chords.Result = Song();
        PlayerViewModel vm = _f.CreateWithTracks(1);

        // 偽：オフにする → 解析しない・表示を消す
        vm.ShowChords = false;
        vm.PlayPause();
        Assert.Empty(_f.Chords.Paths);
        Assert.Empty(vm.ChordLane);

        // 真・真：再生中にオン → 解析する
        vm.ShowChords = true;
        Assert.Single(_f.Chords.Paths);
        Assert.Equal("C", vm.CurrentChordText);

        // 偽：オフ → 消す
        vm.ShowChords = false;
        Assert.Equal(string.Empty, vm.CurrentChordText);
        Assert.Same(ChordTimeline.Empty, vm.Chords);
        vm.ShowChords = false;   // 同じ値

        // 真・偽：曲を閉じた後にオン → 解析しない
        vm.RemoveAt(0);
        vm.ShowChords = true;
        Assert.Single(_f.Chords.Paths);
    }

    [Fact]
    public void 曲を閉じるとコードも消える()
    {
        _f.Chords.Result = Song();
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayPause();
        vm.RemoveAt(0);
        Assert.Empty(vm.ChordLane);
        Assert.Equal(string.Empty, vm.CurrentChordText);
    }

    [Fact]
    public void 表示の設定_保存と復元()
    {
        _f.Settings.Sections[ModeIds.Player] = new PlayerSettings { ShowChords = false };
        PlayerViewModel vm = _f.CreateWithTracks(1);
        Assert.False(vm.ShowChords);
        vm.PlayPause();
        Assert.Empty(_f.Chords.Paths);
        vm.ShowChords = true;
        vm.SaveState();
        Assert.True(((PlayerSettings)_f.Settings.Sections[ModeIds.Player]).ShowChords);
    }

    [Fact]
    public void 破棄_解析を中断()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayPause();
        vm.Dispose();
        Assert.True(_f.Engine.Disposed);
    }
}
