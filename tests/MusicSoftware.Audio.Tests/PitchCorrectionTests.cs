using MusicSoftware.Audio.Dsp;
using MusicSoftware.Audio.Effects;

namespace MusicSoftware.Audio.Tests;

/// <summary>自動ピッチ補正（ScaleQuantizer / PitchCorrectionEffect）のテスト。</summary>
public class PitchCorrectionTests
{
    private const int Rate = 44100;

    private static float[] Sine(double hz, double seconds, int channels = 1, float amp = 0.5f)
    {
        int frames = (int)(Rate * seconds);
        var s = new float[frames * channels];
        for (int f = 0; f < frames; f++)
        {
            float v = (float)(amp * Math.Sin(2 * Math.PI * hz * f / Rate));
            for (int ch = 0; ch < channels; ch++)
            {
                s[f * channels + ch] = v;
            }
        }

        return s;
    }

    /// <summary>エフェクトを block フレームずつかける。</summary>
    private static float[] Run(PitchCorrectionEffect effect, float[] input, int channels, int block = 441)
    {
        effect.Prepare(Rate, channels);
        float[] output = (float[])input.Clone();
        for (int i = 0; i < output.Length; i += block * channels)
        {
            int length = Math.Min(block * channels, output.Length - i);
            effect.Process(output.AsSpan(i, length));
        }

        return output;
    }

    /// <summary>出力の最後の部分の音程（Hz）を、チャンネル ch について調べる。</summary>
    private static double TailPitch(float[] samples, int channels, int ch = 0)
    {
        int frames = samples.Length / channels;
        var mono = new float[4096];
        for (int i = 0; i < mono.Length; i++)
        {
            mono[i] = samples[(frames - mono.Length + i) * channels + ch];
        }

        return PitchDetector.Detect(mono, Rate) ?? double.NaN;
    }

    private static double Cents(double hz, double reference) => 1200 * Math.Log2(hz / reference);

    private static PitchCorrectionEffect Create(int key = 0, PitchCorrectionScale scale = PitchCorrectionScale.Chromatic, float strength = 100, float speed = 0)
    {
        var e = new PitchCorrectionEffect();
        e.FindParameter("key")!.Value = key;
        e.FindParameter("scale")!.Value = (float)scale;
        e.FindParameter("strength")!.Value = strength;
        e.FindParameter("speed")!.Value = speed;
        return e;
    }

    // ── ScaleQuantizer.Contains ──

    [Theory]
    [InlineData(61, 0, PitchCorrectionScale.Chromatic, true)]    // クロマチックは何でも含む
    [InlineData(64, 0, PitchCorrectionScale.Major, true)]        // E は C メジャーに含まれる
    [InlineData(63, 0, PitchCorrectionScale.Major, false)]       // D# は含まれない
    [InlineData(63, 0, PitchCorrectionScale.Minor, true)]        // E♭ は C マイナーに含まれる
    [InlineData(64, 0, PitchCorrectionScale.Minor, false)]       // E は含まれない
    [InlineData(-1, 0, PitchCorrectionScale.Major, true)]        // 負のノート番号でも 12 で割った余りで判定（B）
    [InlineData(66, 7, PitchCorrectionScale.Major, true)]        // F# は G メジャーに含まれる
    [InlineData(65, 7, PitchCorrectionScale.Major, false)]       // F は G メジャーに含まれない
    public void スケール_含まれる音を判定できる(int note, int key, PitchCorrectionScale scale, bool expected)
    {
        Assert.Equal(expected, ScaleQuantizer.Contains(note, key, scale));
    }

    // ── ScaleQuantizer.Nearest ──

    [Theory]
    [InlineData(69.3, 0, PitchCorrectionScale.Chromatic, 69)]    // 近い方（下）
    [InlineData(69.7, 0, PitchCorrectionScale.Chromatic, 70)]    // 近い方（上）
    [InlineData(69.5, 0, PitchCorrectionScale.Chromatic, 69)]    // 真ん中は低い方
    [InlineData(69.0, 0, PitchCorrectionScale.Chromatic, 69)]    // ちょうどならそのまま
    [InlineData(62.9, 0, PitchCorrectionScale.Major, 62)]        // D# より下 → C メジャーの D（上を探して E と比べる）
    [InlineData(63.6, 0, PitchCorrectionScale.Major, 64)]        // D# 付近 → E（上を探す）
    [InlineData(66.4, 0, PitchCorrectionScale.Minor, 67)]        // F# 付近 → C マイナーは F と G、G が近い
    [InlineData(70.39, 11, PitchCorrectionScale.Major, 70)]      // B メジャーの A#
    public void スケール_一番近い音に合わせる(double note, int key, PitchCorrectionScale scale, int expected)
    {
        Assert.Equal(expected, ScaleQuantizer.Nearest(note, key, scale));
    }

    [Theory]
    [InlineData(double.NaN)]                 // 条件1 が真
    [InlineData(double.PositiveInfinity)]    // 条件1 が偽、条件2 が真
    public void スケール_数値でない音程は例外(double note)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ScaleQuantizer.Nearest(note, 0, PitchCorrectionScale.Major));
    }

    [Fact]
    public void スケール_名前の一覧()
    {
        Assert.Equal(12, ScaleQuantizer.KeyNames.Count);
        Assert.Equal("F#", ScaleQuantizer.KeyNames[6]);
        Assert.Equal(new[] { "クロマチック", "メジャー", "マイナー" }, ScaleQuantizer.ScaleNames);
    }

    // ── 計算部分 ──

    [Theory]
    [InlineData(null, 1.0, 0.0)]           // 音程が決まらない → 元のまま
    [InlineData(69.3, 1.0, -0.3)]          // 強さ 100%
    [InlineData(69.3, 0.5, -0.15)]         // 強さ 50%
    [InlineData(69.3, 2.0, -0.3)]          // 1 を超える強さは 1 に収める
    [InlineData(69.3, -1.0, 0.0)]          // 負の強さは 0 に収める
    public void 計算_寄せたい変化量(double? note, double strength, double expected)
    {
        Assert.Equal(expected, PitchCorrectionEffect.DesiredShift(note, 0, PitchCorrectionScale.Chromatic, strength), 6);
    }

    [Fact]
    public void 計算_速さ0はすぐ移り_長いほどゆっくり()
    {
        Assert.Equal(1, PitchCorrectionEffect.SmoothingFactor(0, 1024, Rate));
        Assert.Equal(1, PitchCorrectionEffect.SmoothingFactor(-5, 1024, Rate));
        double fast = PitchCorrectionEffect.SmoothingFactor(20, 1024, Rate);
        double slow = PitchCorrectionEffect.SmoothingFactor(500, 1024, Rate);
        Assert.InRange(fast, 0.6, 0.7);   // 23.2ms / 20ms → 1 - e^-1.16 ≒ 0.687
        Assert.True(slow < fast && slow > 0);
    }

    // ── エフェクト本体 ──

    [Fact]
    public void 本体_初期値と表示()
    {
        var e = new PitchCorrectionEffect();
        Assert.Equal("pitchcorrection", e.TypeId);
        Assert.Equal("自動ピッチ補正", e.Name);
        Assert.Equal(new[] { 0f, 1f, 100f, 50f }, e.Parameters.Select(p => p.Value));
        Assert.Equal(0, e.Key);
        Assert.Equal(PitchCorrectionScale.Major, e.Scale);
        Assert.Equal("C", e.FindParameter("key")!.Label);          // キーとスケールは名前で表示する
        Assert.Equal("メジャー", e.FindParameter("scale")!.Label);
        e.FindParameter("key")!.Value = 6.4f;                       // 選択肢は整数に丸める
        Assert.Equal("F#", e.FindParameter("key")!.Label);
        Assert.Equal(6, e.Key);
        e.FindParameter("key")!.Value = 0;
        Assert.Equal(0, e.TailSeconds);                // 準備前
        e.Prepare(Rate, 1);
        Assert.Equal(4096.0 / Rate, e.TailSeconds, 9);  // 準備後は FFT 2 つ分
        Assert.Null(e.DetectedNote);
        Assert.Equal(0, e.CurrentShift);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void 本体_ずれた音をクロマチックで正しい音に直す(int channels)
    {
        // A4(440Hz) より 35 セント高い音 → 440Hz 付近になる
        double input = 440 * Math.Pow(2, 35 / 1200.0);
        var e = Create();
        float[] output = Run(e, Sine(input, 1.5, channels), channels);
        Assert.InRange(e.DetectedNote!.Value, 69.3, 69.4);
        Assert.InRange(e.CurrentShift, -0.36, -0.34);
        for (int ch = 0; ch < channels; ch++)
        {
            Assert.InRange(Cents(TailPitch(output, channels, ch), 440), -8, 8);
        }

        // 音量は元と同じくらい（振幅 0.5）
        float peak = output[^(4096 * channels)..].Max();
        Assert.InRange(peak, 0.4f, 0.55f);
    }

    [Fact]
    public void 本体_スケール外の音はスケール内の音へ動かす()
    {
        // C# (554.37Hz) を C メジャーで → 近いのは C(523.25) と D(587.33)。少し低めに入れて C へ寄せる
        double input = 440 * Math.Pow(2, (72.8 - 69) / 12);
        var e = Create(key: 0, scale: PitchCorrectionScale.Major);
        float[] output = Run(e, Sine(input, 1.5), 1);
        Assert.InRange(Cents(TailPitch(output, 1), 523.25), -10, 10);
    }

    [Fact]
    public void 本体_強さ0は音程を変えない()
    {
        double input = 450;
        var e = Create(strength: 0);
        float[] output = Run(e, Sine(input, 1.0), 1);
        Assert.Equal(0, e.CurrentShift);
        Assert.InRange(Cents(TailPitch(output, 1), input), -5, 5);
    }

    [Fact]
    public void 本体_速さが遅いと目標へゆっくり近づく()
    {
        double input = 450;   // 目標は -0.39 半音
        var fast = Create(speed: 0);
        var slow = Create(speed: 500);
        float[] signal = Sine(input, 0.2);
        Run(fast, signal, 1);
        Run(slow, signal, 1);
        Assert.True(Math.Abs(slow.CurrentShift) < Math.Abs(fast.CurrentShift));
        Assert.True(Math.Abs(slow.CurrentShift) > 0);
    }

    [Fact]
    public void 本体_無音は補正しない_最初の窓がたまるまでも補正しない()
    {
        var e = Create();
        e.Prepare(Rate, 1);
        // 1 区切り目（窓がまだたまっていない）
        var first = Sine(450, (double)PitchCorrectionEffect.AnalysisHop / Rate);
        e.Process(first);
        Assert.Null(e.DetectedNote);
        Assert.Equal(0, e.CurrentShift);

        var silence = new float[Rate / 2];
        e.Process(silence);
        Assert.Null(e.DetectedNote);
        Assert.Equal(0, e.CurrentShift);
        // 処理の遅れ（窓の重なりを含めて FFT 2 つ分）より後は無音のまま
        Assert.All(silence[(2 * PitchCorrectionEffect.FftSize)..], v => Assert.Equal(0, v, 6));
    }

    [Fact]
    public void 本体_大きなブロックでも1回で処理でき_Resetで状態が消える()
    {
        var e = Create();
        float[] output = Run(e, Sine(450, 1.0), 1, block: Rate);   // 1 秒を一度に渡す
        Assert.NotNull(e.DetectedNote);
        Assert.NotEqual(0, e.CurrentShift);
        Assert.InRange(Cents(TailPitch(output, 1), 440), -8, 8);

        e.Reset();
        Assert.Null(e.DetectedNote);
        Assert.Equal(0, e.CurrentShift);
    }

    [Fact]
    public void 本体_OFFのときは素通し()
    {
        var e = Create();
        e.Enabled = false;
        float[] input = Sine(450, 0.5);
        float[] output = Run(e, input, 1);
        Assert.Equal(input, output);
    }
}
