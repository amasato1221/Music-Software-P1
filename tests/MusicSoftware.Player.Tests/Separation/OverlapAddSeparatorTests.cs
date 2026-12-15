using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation;
using NAudio.Wave;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>区間に分けて重ね合わせる処理・入力の変換・パートの名前のテスト。</summary>
public class OverlapAddSeparatorTests
{
    private const int N = 64;          // 区間の長さ
    private const int Stride = 48;     // 次の区間までのずれ（N - N/4）

    private static (float[] Left, float[] Right) MakeInput(int frames)
    {
        var left = new float[frames];
        var right = new float[frames];
        for (int i = 0; i < frames; i++)
        {
            left[i] = 0.001f * (i + 1);
            right[i] = -0.002f * (i + 1);
        }

        return (left, right);
    }

    [Fact]
    public void 窓は先頭と末尾の4分の1で0から1へ変わり間は1()
    {
        float[] w = OverlapAddSeparator.CreateWindow(16);

        Assert.Equal(16, w.Length);
        Assert.Equal(new[] { 0f, 1f / 3, 2f / 3, 1f }, w[..4], new FloatComparer());
        Assert.All(w[4..12], v => Assert.Equal(1f, v));
        Assert.Equal(new[] { 1f, 2f / 3, 1f / 3, 0f }, w[12..], new FloatComparer());
    }

    [Theory]
    [InlineData(1)]          // 1区間で、重なりより短い（次の区間なし）
    [InlineData(Stride)]     // ちょうど重なりの手前まで（valid == stride → 次なし）
    [InlineData(Stride + 1)] // 満杯でないが重なりより先まである（次あり）
    [InlineData(N)]          // ちょうど1区間（満杯 → 次あり）
    [InlineData(N + 1)]
    [InlineData(Stride * 3)]
    [InlineData(1000)]
    public void 分離結果は入力に係数をかけたものと一致し長さも同じ(int frames)
    {
        var (left, right) = MakeInput(frames);
        var model = new FakeStemModel(N);
        var sink = new RecordingSink();

        long written = OverlapAddSeparator.Separate(model, new ArrayStereoSource(left, right), sink, null, CancellationToken.None);

        Assert.Equal(frames, written);
        // 区間の数は Demucs と同じ ceil(長さ / ずれ)
        Assert.Equal(Math.Max(1, (frames + Stride - 1) / Stride), model.Runs);
        for (int s = 0; s < 4; s++)
        {
            var (outL, outR) = sink.Stems[s];
            Assert.Equal(frames, outL.Count);
            Assert.Equal(frames, outR.Count);

            // 先頭のサンプルは窓が 0 なので 0（Demucs と同じ）。それ以外は 入力 ×（パート番号＋1）
            Assert.Equal(0f, outL[0]);
            Assert.Equal(0f, outR[0]);
            for (int i = 1; i < frames; i++)
            {
                Assert.Equal(left[i] * (s + 1), outL[i], 4);
                Assert.Equal(right[i] * (s + 1), outR[i], 4);
            }
        }
    }

    [Fact]
    public void 入力が空ならモデルを呼ばず何も書かない()
    {
        var model = new FakeStemModel(N);
        var sink = new RecordingSink();
        var progress = new List<long>();

        long written = OverlapAddSeparator.Separate(model, new ArrayStereoSource([], []), sink, progress.Add, CancellationToken.None);

        Assert.Equal(0, written);
        Assert.Equal(0, model.Runs);
        Assert.Empty(sink.Stems);
        Assert.Empty(progress);
    }

    [Fact]
    public void 読み出しが少しずつしか返さなくても区間を埋めてから処理する()
    {
        var (left, right) = MakeInput(200);
        var source = new ArrayStereoSource(left, right, maxPerRead: 10);
        var sink = new RecordingSink();

        OverlapAddSeparator.Separate(new FakeStemModel(N), source, sink, null, CancellationToken.None);

        Assert.True(source.Reads > 10);
        Assert.Equal(200, sink.Stems[0].Left.Count);
        Assert.Equal(left[150] * 1, sink.Stems[0].Left[150], 4);
    }

    [Fact]
    public void 進み具合は確定したフレーム数を増えながら返し最後は全体()
    {
        var (left, right) = MakeInput(150);
        var progress = new List<long>();
        var sink = new RecordingSink();

        OverlapAddSeparator.Separate(new FakeStemModel(N), new ArrayStereoSource(left, right), sink, progress.Add, CancellationToken.None);

        // 150 フレーム：48, 96, 144 で確定し、最後の区間で残り 6
        Assert.Equal(new long[] { 48, 96, 144, 150 }, progress);
        Assert.Equal(new[] { 48, 48, 48, 6 }, sink.WriteSizes);
    }

    [Fact]
    public void 中止されていれば区間を処理する前に止まる()
    {
        var (left, right) = MakeInput(500);
        using var cts = new CancellationTokenSource();
        var model = new FakeStemModel(N) { OnRun = runs => { if (runs == 2) cts.Cancel(); } };

        Assert.Throws<OperationCanceledException>(() =>
            OverlapAddSeparator.Separate(model, new ArrayStereoSource(left, right), new RecordingSink(), null, cts.Token));
        Assert.Equal(2, model.Runs);
    }

    [Fact]
    public void 区間が短すぎるモデルや空の引数は受け付けない()
    {
        var source = new ArrayStereoSource([1f], [1f]);
        var sink = new RecordingSink();

        Assert.Throws<ArgumentException>(() => OverlapAddSeparator.Separate(new FakeStemModel(OverlapAddSeparator.MinSegmentLength - 1), source, sink, null, CancellationToken.None));
        Assert.Throws<ArgumentNullException>(() => OverlapAddSeparator.Separate(null!, source, sink, null, CancellationToken.None));
        Assert.Throws<ArgumentNullException>(() => OverlapAddSeparator.Separate(new FakeStemModel(), null!, sink, null, CancellationToken.None));
        Assert.Throws<ArgumentNullException>(() => OverlapAddSeparator.Separate(new FakeStemModel(), source, null!, null, CancellationToken.None));
    }

    [Fact]
    public void 区間の長さちょうど最小でも動く()
    {
        var (left, right) = MakeInput(20);
        var sink = new RecordingSink();

        long written = OverlapAddSeparator.Separate(new FakeStemModel(OverlapAddSeparator.MinSegmentLength), new ArrayStereoSource(left, right), sink, null, CancellationToken.None);

        Assert.Equal(20, written);
        Assert.Equal(left[10] * 2, sink.Stems[1].Left[10], 4);
    }

    // ───────────── 入力の変換 ─────────────

    private static float[] ReadAll(IStereoSource source, int chunk, out float[] right)
    {
        var l = new List<float>();
        var r = new List<float>();
        var bl = new float[chunk];
        var br = new float[chunk];
        int read;
        while ((read = source.Read(bl, br)) > 0)
        {
            l.AddRange(bl[..read]);
            r.AddRange(br[..read]);
        }

        right = r.ToArray();
        return l.ToArray();
    }

    [Fact]
    public void ステレオで周波数が同じならそのまま左右に分ける()
    {
        var source = new SampleProviderStereoSource(new ArrayDecoder([0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f], 44100, 2), 44100);

        float[] left = ReadAll(source, 2, out float[] right);

        Assert.Equal(new[] { 0.1f, 0.3f, 0.5f }, left);
        Assert.Equal(new[] { 0.2f, 0.4f, 0.6f }, right);
    }

    [Fact]
    public void モノラルは左右に同じ音を入れる()
    {
        var source = new SampleProviderStereoSource(new ArrayDecoder([0.1f, 0.2f, 0.3f], 44100, 1), 44100);

        float[] left = ReadAll(source, 8, out float[] right);

        Assert.Equal(new[] { 0.1f, 0.2f, 0.3f }, left);
        Assert.Equal(left, right);
    }

    [Fact]
    public void 三チャンネル以上は最初の二チャンネルを使う()
    {
        var source = new SampleProviderStereoSource(new ArrayDecoder([1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f], 44100, 4), 44100);

        float[] left = ReadAll(source, 8, out float[] right);

        Assert.Equal(new[] { 1f, 5f }, left);
        Assert.Equal(new[] { 2f, 6f }, right);
    }

    [Fact]
    public void 周波数が違えばモデルの周波数に変換する()
    {
        var source = new SampleProviderStereoSource(new ArrayDecoder(new float[48000 * 2], 48000, 2), 44100);

        float[] left = ReadAll(source, 4096, out _);

        // 1秒分 → 約 44100 フレーム
        Assert.InRange(left.Length, 43000, 45200);
    }

    /// <summary>Issue #129：48kHz の曲を変換しても高音（16kHz）が削れず、長さもちょうど 44100 フレームになる。</summary>
    [Fact]
    public void 周波数の変換で高音が削れない()
    {
        var samples = new float[48000 * 2];
        for (int f = 0; f < 48000; f++)
        {
            samples[f * 2] = samples[f * 2 + 1] = (float)(0.5 * Math.Sin(2 * Math.PI * 16000 * f / 48000));
        }

        var source = new SampleProviderStereoSource(new ArrayDecoder(samples, 48000, 2), 44100);
        float[] left = ReadAll(source, 4096, out float[] right);

        Assert.Equal(44100, left.Length);
        foreach (float[] channel in new[] { left, right })
        {
            double sum = 0;
            for (int i = 11025; i < 33075; i++)
            {
                sum += channel[i] * channel[i];
            }

            double db = 20 * Math.Log10(Math.Sqrt(sum / 22050) / (0.5 / Math.Sqrt(2)));
            Assert.InRange(db, -0.2, 0.2);   // 旧 WDL 既定では約 -11dB
        }
    }

    [Fact]
    public void 入力の変換は空の引数や0以下の周波数を受け付けない()
    {
        Assert.Throws<ArgumentNullException>(() => new SampleProviderStereoSource(null!, 44100));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SampleProviderStereoSource(new ArrayDecoder([0f, 0f]), 0));
    }

    // ───────────── パートの名前 ─────────────

    [Fact]
    public void パートの名前とファイル名()
    {
        Assert.Equal(new[] { StemKind.Drums, StemKind.Bass, StemKind.Other, StemKind.Vocals }, StemKinds.All);
        Assert.Equal(new[] { "ドラム", "ベース", "その他", "ボーカル" }, StemKinds.All.Select(StemKinds.DisplayName));
        Assert.Equal(new[] { "drums.wav", "bass.wav", "other.wav", "vocals.wav" }, StemKinds.All.Select(StemKinds.FileName));
        Assert.Throws<ArgumentOutOfRangeException>(() => StemKinds.DisplayName((StemKind)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => StemKinds.FileName((StemKind)99));
    }

    private sealed class FloatComparer : IEqualityComparer<float>
    {
        public bool Equals(float x, float y) => Math.Abs(x - y) < 1e-6f;

        public int GetHashCode(float obj) => 0;
    }
}
