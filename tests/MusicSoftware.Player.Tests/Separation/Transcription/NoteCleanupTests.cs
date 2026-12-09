using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Tests.Separation.Transcription;

public sealed class NoteCleanupTests
{
    private static TranscribedNote N(double start, double end, int note, double amp) => new(start, end, note, amp);

    [Fact]
    public void 重ならない音はそのまま()
    {
        var notes = NoteCleanup.MakeMonophonic([N(1, 2, 40, 0.5), N(0, 1, 41, 0.9)], 0.05);
        Assert.Equal([41, 40], notes.Select(n => n.Note));
    }

    [Fact]
    public void 強い音を優先し_弱い音は重なる部分を削る()
    {
        // 強い音 1～2 秒、弱い音 0.5～3 秒 → 弱い音はいちばん長い隙間（2～3 秒）に入る
        var notes = NoteCleanup.MakeMonophonic([N(0.5, 3, 40, 0.3), N(1, 2, 52, 0.9)], 0.05);
        Assert.Equal(2, notes.Count);
        Assert.Equal(N(1, 2, 52, 0.9), notes[0]);
        Assert.Equal(N(2, 3, 40, 0.3), notes[1]);
    }

    [Fact]
    public void 前の隙間の方が長ければ前に入る()
    {
        var notes = NoteCleanup.MakeMonophonic([N(0, 2.5, 40, 0.3), N(2, 3, 52, 0.9)], 0.05);
        Assert.Equal(N(0, 2, 40, 0.3), notes[0]);
    }

    [Fact]
    public void 削った残りが短ければ捨てる_すっぽり隠れる音も捨てる()
    {
        var notes = NoteCleanup.MakeMonophonic([N(0.99, 2.02, 40, 0.3), N(1, 2, 52, 0.9), N(1.2, 1.5, 45, 0.5)], 0.05);
        Assert.Equal(N(1, 2, 52, 0.9), Assert.Single(notes));
    }

    [Fact]
    public void 隙間は置いた音の並びから求める()
    {
        var placed = new List<TranscribedNote> { N(3, 4, 1, 1), N(1, 2, 1, 1), N(1.5, 2.5, 1, 1), N(10, 11, 1, 1) };
        Assert.Equal([(0.0, 1.0), (2.5, 3.0), (4.0, 5.0)], NoteCleanup.FreeGaps(placed, 0, 5));
        Assert.Equal([(4.0, 5.0)], NoteCleanup.FreeGaps(placed, 3.5, 5));
        Assert.Empty(NoteCleanup.FreeGaps(placed, 3, 4));
    }

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => NoteCleanup.MakeMonophonic(null!, 0.05));
        Assert.Throws<ArgumentOutOfRangeException>(() => NoteCleanup.MakeMonophonic([], 0));
    }

    [Theory]
    // 始まり秒, 終わり秒, テンポ, グリッド, 始まり拍, 長さ拍
    [InlineData(1.0, 1.5, 120, 0, 2.0, 1.0)]
    [InlineData(-0.1, 0.5, 120, 0, 0.0, 1.0)] // 負の位置は 0
    [InlineData(1.0, 0.9, 120, 0, 2.0, 0.0)] // 終わりが前なら長さ 0
    [InlineData(1.06, 1.3, 120, 0.25, 2.0, 0.5)] // 16分に揃える（2.12→2.0、2.6→2.5）
    [InlineData(1.0, 1.01, 120, 0.25, 2.0, 0.25)] // 揃えると長さ 0 になるときは 1 グリッド
    [InlineData(0.5, 1.0, 60, 0.5, 0.5, 0.5)]
    public void 秒を拍にしてグリッドに揃える(double start, double end, double tempo, double grid, double startBeat, double length)
    {
        (double s, double l) = BeatPlacement.Place(start, end, tempo, grid);
        Assert.Equal(startBeat, s, 9);
        Assert.Equal(length, l, 9);
    }

    [Fact]
    public void テンポが0以下なら例外_強さは1から127()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BeatPlacement.Place(0, 1, 0, 0));
        Assert.Equal(1, BeatPlacement.ToVelocity(0));
        Assert.Equal(64, BeatPlacement.ToVelocity(0.5));
        Assert.Equal(127, BeatPlacement.ToVelocity(2));
        Assert.Equal(1.5, BeatPlacement.ToBeats(0.75, 120), 9);
    }
}
