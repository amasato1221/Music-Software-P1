using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Tests.Separation.Transcription;

public sealed class NoteDecoderTests
{
    private const int P = BasicPitch.PitchCount;

    /// <summary>n フレームの空の出力</summary>
    private static (float[] Frames, float[] Onsets) Empty(int n) => (new float[n * P], new float[n * P]);

    private static void Fill(float[] data, int from, int to, int pitch, float value)
    {
        for (int t = from; t < to; t++)
        {
            data[t * P + pitch] = value;
        }
    }

    private static NoteDecoderOptions Plain => new() { InferOnsets = false, UseMelodiaTrick = false };

    [Fact]
    public void 出だしから鳴っている間を1つの音符にする()
    {
        var (frames, onsets) = Empty(100);
        Fill(frames, 10, 40, 39, 0.8f);
        onsets[10 * P + 39] = 0.9f;
        var notes = NoteDecoder.Decode(new NotePosteriors(100, P, frames, onsets), Plain);

        TranscribedNote note = Assert.Single(notes);
        Assert.Equal(60, note.Note);
        Assert.Equal(BasicPitch.FrameToSeconds(10), note.StartSeconds, 6);
        Assert.Equal(BasicPitch.FrameToSeconds(40), note.EndSeconds, 6);
        Assert.Equal(0.8, note.Amplitude, 5);
    }

    [Theory]
    // 出だしの値, 前のフレーム, 後のフレーム, 拾うか（しきい値以上 かつ 前より大きい かつ 後より大きい）
    [InlineData(0.9f, 0.1f, 0.1f, true)]
    [InlineData(0.4f, 0.1f, 0.1f, false)] // しきい値未満
    [InlineData(0.9f, 0.9f, 0.1f, false)] // 前と同じ（山でない）
    [InlineData(0.9f, 0.1f, 0.95f, false)] // 後の方が大きい（後のフレームの方が出だしになる）
    public void 出だしは_しきい値以上の山だけを拾う(float value, float before, float after, bool expected)
    {
        // 前後のフレームがそれ自体で山にならないよう、その外側を同じ値にしておく

        var (frames, onsets) = Empty(100);
        Fill(frames, 10, 40, 39, 0.8f);
        onsets[9 * P + 39] = before;
        onsets[10 * P + 39] = value;
        onsets[11 * P + 39] = after;
        onsets[8 * P + 39] = before;
        onsets[12 * P + 39] = after;
        var notes = NoteDecoder.Decode(new NotePosteriors(100, P, frames, onsets), Plain);
        Assert.Equal(expected, notes.Any(n => Math.Abs(n.StartSeconds - BasicPitch.FrameToSeconds(10)) < 1e-9));
    }

    [Fact]
    public void 最初と最後のフレームの出だしは使わない()
    {
        var (frames, onsets) = Empty(50);
        Fill(frames, 0, 50, 39, 0.8f);
        onsets[0 * P + 39] = 0.9f;
        onsets[49 * P + 39] = 0.9f;
        Assert.Empty(NoteDecoder.Decode(new NotePosteriors(50, P, frames, onsets), Plain));
    }

    [Theory]
    [InlineData(12, true)] // 12 フレーム > 11
    [InlineData(11, false)] // 11 フレーム以下は捨てる
    public void 短すぎる音は捨てる(int length, bool kept)
    {
        var (frames, onsets) = Empty(100);
        Fill(frames, 10, 10 + length, 39, 0.8f);
        onsets[10 * P + 39] = 0.9f;
        Assert.Equal(kept, NoteDecoder.Decode(new NotePosteriors(100, P, frames, onsets), Plain).Count == 1);
    }

    [Fact]
    public void 少しの途切れは続けてひとつの音にする()
    {
        var (frames, onsets) = Empty(100);
        Fill(frames, 10, 30, 39, 0.8f);
        Fill(frames, 35, 50, 39, 0.8f); // 5 フレームの途切れ（11 未満）
        onsets[10 * P + 39] = 0.9f;
        TranscribedNote note = Assert.Single(NoteDecoder.Decode(new NotePosteriors(100, P, frames, onsets), Plain));
        Assert.Equal(BasicPitch.FrameToSeconds(50), note.EndSeconds, 6);
    }

    [Fact]
    public void 一度使った音と隣の半音は_ほかの出だしから使わない()
    {
        var (frames, onsets) = Empty(100);
        Fill(frames, 10, 40, 39, 0.8f);
        Fill(frames, 10, 40, 40, 0.8f);
        onsets[10 * P + 39] = 0.9f;
        onsets[10 * P + 40] = 0.9f;
        // 高い方（40）を先に取り、39 はそのせいで鳴っていないことになる
        TranscribedNote note = Assert.Single(NoteDecoder.Decode(new NotePosteriors(100, P, frames, onsets), Plain));
        Assert.Equal(61, note.Note);
    }

    [Fact]
    public void 端の半音でも隣を消せる()
    {
        var (frames, onsets) = Empty(100);
        Fill(frames, 10, 40, 0, 0.8f);
        Fill(frames, 10, 40, P - 1, 0.8f);
        onsets[10 * P] = 0.9f;
        onsets[10 * P + P - 1] = 0.9f;
        var notes = NoteDecoder.Decode(new NotePosteriors(100, P, frames, onsets), Plain);
        Assert.Equal([21, 108], notes.Select(n => n.Note));
    }

    [Fact]
    public void 出だしがなくても_続いている音を拾う_melodia()
    {
        var (frames, onsets) = Empty(100);
        Fill(frames, 20, 60, 39, 0.8f);
        frames[40 * P + 39] = 0.9f; // ここがいちばん強い
        var options = Plain with { UseMelodiaTrick = true };
        TranscribedNote note = Assert.Single(NoteDecoder.Decode(new NotePosteriors(100, P, frames, onsets), options));
        Assert.Equal(60, note.Note);
        Assert.Equal(BasicPitch.FrameToSeconds(20), note.StartSeconds, 6);
        // melodia では、終わりは確からしさがしきい値以上の最後のフレーム（Python 版と同じ）
        Assert.Equal(BasicPitch.FrameToSeconds(59), note.EndSeconds, 6);

        // 使わない設定なら拾わない
        Assert.Empty(NoteDecoder.Decode(new NotePosteriors(100, P, frames, onsets), Plain));
    }

    [Fact]
    public void melodia_で短すぎる音は捨てる_端の半音も扱える()
    {
        var (frames, onsets) = Empty(100);
        Fill(frames, 20, 25, 0, 0.8f);
        Fill(frames, 50, 55, P - 1, 0.8f);
        var options = Plain with { UseMelodiaTrick = true };
        Assert.Empty(NoteDecoder.Decode(new NotePosteriors(100, P, frames, onsets), options));
    }

    [Fact]
    public void melodia_で曲の頭から鳴っている音も拾う()
    {
        var (frames, onsets) = Empty(60);
        Fill(frames, 0, 60, 39, 0.8f);
        var options = Plain with { UseMelodiaTrick = true };
        TranscribedNote note = Assert.Single(NoteDecoder.Decode(new NotePosteriors(60, P, frames, onsets), options));
        Assert.Equal(0, note.StartSeconds, 6);
    }

    [Fact]
    public void 何もなければ空_フレーム0でも動く()
    {
        Assert.Empty(NoteDecoder.Decode(new NotePosteriors(0, P, [], []), new NoteDecoderOptions()));
        var (frames, onsets) = Empty(30);
        Assert.Empty(NoteDecoder.Decode(new NotePosteriors(30, P, frames, onsets), new NoteDecoderOptions()));
    }

    [Theory]
    // 最低, 最高, 60 が残るか, 40 が残るか
    [InlineData(null, null, true, true)]
    [InlineData(50, null, true, false)]
    [InlineData(null, 50, false, true)]
    [InlineData(50, 70, true, false)]
    [InlineData(-10, 200, true, true)] // 範囲外の指定は端に寄せる
    public void 音域の外の音は使わない(int? min, int? max, bool keep60, bool keep40)
    {
        var (frames, onsets) = Empty(100);
        Fill(frames, 10, 40, 60 - 21, 0.8f);
        Fill(frames, 50, 80, 40 - 21, 0.8f);
        onsets[10 * P + 60 - 21] = 0.9f;
        onsets[50 * P + 40 - 21] = 0.9f;
        var notes = NoteDecoder.Decode(new NotePosteriors(100, P, frames, onsets), Plain with { MinNote = min, MaxNote = max });
        Assert.Equal(keep60, notes.Any(n => n.Note == 60));
        Assert.Equal(keep40, notes.Any(n => n.Note == 40));
    }

    [Fact]
    public void 鳴り始めの急な増え方も出だしとみなす()
    {
        var (frames, onsets) = Empty(100);
        Fill(frames, 10, 40, 39, 0.8f);
        onsets[70 * P + 10] = 0.9f; // 別の場所に出だしがある（倍率の元）
        Fill(frames, 70, 90, 10, 0.8f);
        var notes = NoteDecoder.Decode(new NotePosteriors(100, P, frames, onsets), Plain with { InferOnsets = true });
        Assert.Contains(notes, n => n.Note == 60 && Math.Abs(n.StartSeconds - BasicPitch.FrameToSeconds(10)) < 1e-6);

        // 増え方で見ない設定なら、出だしのない 60 は拾わない
        notes = NoteDecoder.Decode(new NotePosteriors(100, P, frames, onsets), Plain);
        Assert.DoesNotContain(notes, n => n.Note == 60);
    }

    [Fact]
    public void 増え方がどこにもなければ出だしはそのまま()
    {
        var onsets = new float[3 * P];
        onsets[P + 5] = 0.7f;
        NoteDecoder.InferOnsets(onsets, new float[3 * P], 3, P);
        Assert.Equal(0.7f, onsets[P + 5]);
        // 出だしの配列が空でも動く
        NoteDecoder.InferOnsets([], [], 0, P);
    }

    [Fact]
    public void 元の配列は書き換えない()
    {
        var (frames, onsets) = Empty(100);
        Fill(frames, 10, 40, 39, 0.8f);
        onsets[10 * P + 39] = 0.9f;
        var posteriors = new NotePosteriors(100, P, frames, onsets);
        NoteDecoder.Decode(posteriors, new NoteDecoderOptions { MaxNote = 30 });
        Assert.Equal(0.8f, posteriors.Frames[10 * P + 39]);
        Assert.Equal(0.9f, posteriors.Onsets[10 * P + 39]);
    }

    [Fact]
    public void 引数がないときは例外()
    {
        Assert.Throws<ArgumentNullException>(() => NoteDecoder.Decode(null!, new NoteDecoderOptions()));
        Assert.Throws<ArgumentNullException>(() => NoteDecoder.Decode(new NotePosteriors(0, P, [], []), null!));
    }
}
