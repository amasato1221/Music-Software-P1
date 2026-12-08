using MusicSoftware.Audio.Effects;
using MusicSoftware.Audio.Effects.Guitar;
using NAudio.Wave;

namespace MusicSoftware.Audio.Tests;

/// <summary>ギター用エフェクト（アンプ・キャビネット・ワウ・ペダルボード）のテスト。</summary>
public class GuitarEffectTests
{
    private const int Rate = 48000;

    /// <summary>テスト用のペダル。足し算か掛け算をする（順番の確認用）。</summary>
    private sealed class MathPedal(string typeId, float add, float multiply, double tail = 0) : IEffect
    {
        public int ResetCount { get; private set; }

        public string TypeId => typeId;

        public string Name => typeId;

        public bool Enabled { get; set; } = true;

        public IReadOnlyList<EffectParameter> Parameters { get; } = Array.Empty<EffectParameter>();

        public double TailSeconds => tail;

        public ISampleProvider Attach(ISampleProvider input) => input;

        public void Prepare(int sampleRate, int channels)
        {
        }

        public void Process(Span<float> samples)
        {
            if (!Enabled)
            {
                return;
            }

            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = (samples[i] + add) * multiply;
            }
        }

        public void Reset() => ResetCount++;
    }

    private static float[] Run(IEffect effect, float[] input, int channels = 1)
    {
        float[] s = (float[])input.Clone();
        effect.Prepare(Rate, channels);
        effect.Process(s);
        return s;
    }

    private static void Set(IEffect effect, string key, float value) => effect.Parameters.Single(p => p.Key == key).Value = value;

    private static float Rms(float[] s, int skip = 4800) => TestAudio.Rms(s.AsSpan(skip));

    private static float[] Sine(double hz, float amp = 0.5f, int frames = 24000, int channels = 1) => TestAudio.Sine(hz, Rate, frames, channels, amp);

    // ───────────── アンプ ─────────────

    [Fact]
    public void アンプ_ギター用とベース用で種類IDと型の数が違う()
    {
        var guitar = new AmpEffect();
        var bass = new AmpEffect(bass: true);
        Assert.Equal(AmpEffect.GuitarId, guitar.TypeId);
        Assert.Equal("ギターアンプ", guitar.Name);
        Assert.False(guitar.IsBass);
        Assert.Equal(new[] { "クリーン", "クランチ", "ハイゲイン" }, guitar.Parameters[0].Labels);
        Assert.Equal(AmpEffect.BassId, bass.TypeId);
        Assert.Equal("ベースアンプ", bass.Name);
        Assert.True(bass.IsBass);
        Assert.Equal(new[] { "クリーン", "ドライブ" }, bass.Parameters[0].Labels);
        Assert.Equal(new[] { "model", "gain", "bass", "mid", "treble", "presence", "master" }, guitar.Parameters.Select(p => p.Key));
        Assert.Equal(0, guitar.TailSeconds);
    }

    [Theory]
    [InlineData(0f, "クリーン")]
    [InlineData(1.4f, "クランチ")]
    [InlineData(1.5f, "ハイゲイン")]
    [InlineData(99f, "ハイゲイン")]
    public void アンプ_型は四捨五入した番号で選ばれる(float value, string expected)
    {
        var amp = new AmpEffect();
        amp.Parameters[0].Value = value;
        Assert.Equal(expected, amp.Model.Name);
    }

    [Fact]
    public void アンプ_無音は無音のまま()
    {
        float[] output = Run(new AmpEffect(), new float[4800]);
        Assert.All(output, v => Assert.Equal(0f, v, 6));
    }

    [Fact]
    public void アンプ_ゲインを上げると音が大きく歪む()
    {
        float[] input = Sine(220, 0.1f);
        var low = new AmpEffect();
        Set(low, "model", 1);
        Set(low, "gain", 0);
        var high = new AmpEffect();
        Set(high, "model", 1);
        Set(high, "gain", 10);
        float lowRms = Rms(Run(low, input));
        float highRms = Rms(Run(high, input));
        Assert.True(highRms > lowRms * 2, $"low={lowRms} high={highRms}");

        // 深く歪むと波の山が平らになる（ピークと実効値の比が正弦波の √2 より小さくなる）
        float[] crushed = Run(high, input);
        float crest = TestAudio.Peak(crushed.AsSpan(4800)) / Rms(crushed);
        Assert.True(crest < 1.3f, $"crest={crest}");
    }

    [Fact]
    public void アンプ_型ごとに音が違う()
    {
        float[] input = Sine(220, 0.2f);
        var outputs = Enumerable.Range(0, 3).Select(m =>
        {
            var amp = new AmpEffect();
            Set(amp, "model", m);
            return Run(amp, input);
        }).ToList();
        Assert.NotEqual(Rms(outputs[0]), Rms(outputs[1]));
        Assert.NotEqual(Rms(outputs[1]), Rms(outputs[2]));
    }

    [Theory]
    [InlineData("bass", 100)]
    [InlineData("mid", 700)]
    [InlineData("treble", 5000)]
    [InlineData("presence", 6000)]
    public void アンプ_トーンのつまみを上げるとその帯域が大きくなる(string key, double hz)
    {
        // クリーン・ゲイン 0 でほぼ歪まない状態にして、帯域の増減だけを見る
        float[] input = Sine(hz, 0.02f);
        float Measure(float knob)
        {
            var amp = new AmpEffect();
            Set(amp, "gain", 0);
            Set(amp, key, knob);
            return Rms(Run(amp, input));
        }

        Assert.True(Measure(10) > Measure(0) * 1.5f, $"{key}: 0={Measure(0)} 10={Measure(10)}");
    }

    [Fact]
    public void アンプ_マスターで音量が変わる()
    {
        float[] input = Sine(440, 0.1f);
        var quiet = new AmpEffect();
        Set(quiet, "master", -30);
        var loud = new AmpEffect();
        Set(loud, "master", 6);
        Assert.True(Rms(Run(loud, input)) > Rms(Run(quiet, input)) * 10);
    }

    [Fact]
    public void アンプ_途中でつまみを変えると係数が作り直され_変えなければそのまま()
    {
        var amp = new AmpEffect();
        amp.Prepare(Rate, 1);
        float[] a = Sine(440, 0.1f, 4800);
        float[] b = (float[])a.Clone();
        amp.Process(a);
        amp.Reset();
        amp.Process(b);
        Assert.Equal(a, b);

        amp.Reset();
        float[] c = Sine(440, 0.1f, 4800);
        Set(amp, "treble", 10);
        amp.Process(c);
        Assert.NotEqual(a, c);
    }

    [Fact]
    public void アンプ_ステレオは左右を別々に処理する()
    {
        var input = new float[9600];
        for (int f = 0; f < 4800; f++)
        {
            input[f * 2] = (float)(0.3 * Math.Sin(2 * Math.PI * 440 * f / Rate));
        }

        float[] output = Run(new AmpEffect(), input, channels: 2);
        Assert.True(output.Where((_, i) => i % 2 == 0).Max(Math.Abs) > 0.01f);
        Assert.All(output.Where((_, i) => i % 2 == 1), v => Assert.Equal(0f, v, 6));
    }

    [Fact]
    public void アンプ_準備し直すとチャンネル数に合わせて作り直す()
    {
        var amp = new AmpEffect();
        Run(amp, Sine(440, 0.1f, 480), channels: 1);
        float[] stereo = Run(amp, Sine(440, 0.1f, 480, 2), channels: 2);
        Assert.Equal(2, amp.Channels);
        Assert.Equal(stereo.Where((_, i) => i % 2 == 0), stereo.Where((_, i) => i % 2 == 1));
    }

    // ───────────── キャビネット ─────────────

    [Fact]
    public void キャビネット_初期値と選択肢()
    {
        var cab = new CabinetEffect();
        Assert.Equal(CabinetEffect.Id, cab.TypeId);
        Assert.Equal("キャビネット", cab.Name);
        Assert.Equal("4x12 クローズド", cab.Cabinet.Name);
        Assert.Equal("ダイナミック", cab.Mic.Name);
        Assert.Equal(5, cab.Parameters[0].Labels!.Count);
        Assert.Equal(3, cab.Parameters[1].Labels!.Count);
        Assert.Equal(CabinetEffect.MaxReflectionMs / 1000.0, cab.TailSeconds);
    }

    [Theory]
    [InlineData(0f, 0f, 5200f)]
    [InlineData(100f, 0f, 2600f)]
    [InlineData(0f, 100f, 4160f)]
    [InlineData(100f, 100f, 2080f)]
    public void キャビネット_端や遠くほど高音の上限が下がる(float position, float distance, float expected)
    {
        CabinetModel cab = CabinetEffect.Cabinets[2];
        Assert.Equal(expected, CabinetEffect.EffectiveLowPassHz(cab, position, distance), 1);
    }

    // 判定条件 OpenBack（真/偽）× 距離（0/100）の組み合わせ
    [Theory]
    [InlineData(0, 0f, 1f, 0.25f)]
    [InlineData(0, 100f, 6f, 0.5f)]
    [InlineData(2, 0f, 1f, 0.1f)]
    [InlineData(2, 100f, 6f, 0.35f)]
    public void キャビネット_反射音は裏が開いた箱と遠いほど強い(int cabinet, float distance, float delayMs, float gain)
    {
        (float d, float g) = CabinetEffect.Reflection(CabinetEffect.Cabinets[cabinet], distance);
        Assert.Equal(delayMs, d, 3);
        Assert.Equal(gain, g, 3);
    }

    [Fact]
    public void キャビネット_計算の関数はnullを受け付けない()
    {
        Assert.Throws<ArgumentNullException>(() => CabinetEffect.EffectiveLowPassHz(null!, 0, 0));
        Assert.Throws<ArgumentNullException>(() => CabinetEffect.Reflection(null!, 0));
    }

    [Fact]
    public void キャビネット_高い音ほど小さくなる()
    {
        float mid = Rms(Run(new CabinetEffect(), Sine(1000)));
        float high = Rms(Run(new CabinetEffect(), Sine(10000)));
        Assert.True(high < mid * 0.2f, $"1k={mid} 10k={high}");
    }

    [Fact]
    public void キャビネット_マイクを端に動かすと高音が減る()
    {
        var center = new CabinetEffect();
        Set(center, "position", 0);
        var edge = new CabinetEffect();
        Set(edge, "position", 100);
        float[] input = Sine(4000);
        Assert.True(Rms(Run(edge, input)) < Rms(Run(center, input)) * 0.8f);
    }

    [Fact]
    public void キャビネット_箱とマイクの種類で音が違う()
    {
        float[] input = Sine(3000);
        var rmsByCabinet = Enumerable.Range(0, CabinetEffect.Cabinets.Count).Select(i =>
        {
            var cab = new CabinetEffect();
            Set(cab, "cabinet", i);
            return Rms(Run(cab, input));
        }).ToList();
        Assert.Equal(rmsByCabinet.Count, rmsByCabinet.Distinct().Count());

        var rmsByMic = Enumerable.Range(0, CabinetEffect.Mics.Count).Select(i =>
        {
            var cab = new CabinetEffect();
            Set(cab, "mic", i);
            return Rms(Run(cab, input));
        }).ToList();
        Assert.Equal(rmsByMic.Count, rmsByMic.Distinct().Count());
    }

    [Fact]
    public void キャビネット_ミックス0は素通し_出力で音量が変わる()
    {
        float[] input = Sine(1000, 0.3f, 4800);
        var dry = new CabinetEffect();
        Set(dry, "mix", 0);
        Assert.Equal(input, Run(dry, input));

        var quiet = new CabinetEffect();
        Set(quiet, "output", -12);
        var loud = new CabinetEffect();
        Set(loud, "output", 12);
        Assert.True(Rms(Run(loud, input), 0) > Rms(Run(quiet, input), 0) * 10);
    }

    [Fact]
    public void キャビネット_リセットすると最初と同じ結果になる()
    {
        var cab = new CabinetEffect();
        float[] first = Run(cab, Sine(500, 0.3f, 4800));
        cab.Reset();
        float[] second = Run(cab, Sine(500, 0.3f, 4800));
        Assert.Equal(first, second);
    }

    // ───────────── ワウ ─────────────

    [Theory]
    [InlineData(0f, 400f)]
    [InlineData(1f, 2200f)]
    [InlineData(-1f, 400f)]
    [InlineData(2f, 2200f)]
    public void ワウ_ペダル位置から中心周波数(float position, float expected)
    {
        Assert.Equal(expected, WahEffect.PositionToFrequency(position), 1);
    }

    [Theory]
    [InlineData(0, 0.3f, 0.5f, 0.9f, 0.0, 0.3f)] // 手動：ペダルの位置
    [InlineData(1, 0.3f, 0.5f, 0.1f, 0.0, 0.4f)] // オート：音量×感度×8
    [InlineData(1, 0.3f, 1f, 0.5f, 0.0, 1f)] // オート：1 を超えたら 1
    [InlineData(1, 0.3f, 0f, 0.5f, 0.0, 0f)] // オート：感度 0 なら 0
    [InlineData(2, 0.3f, 0.5f, 0.9f, 0.0, 0.5f)] // ゆらし：位相 0 で真ん中
    [InlineData(2, 0.3f, 0.5f, 0.9f, Math.PI / 2, 1f)] // ゆらし：位相 π/2 で踏みきり
    public void ワウ_モードごとのペダル位置(int mode, float pedal, float sensitivity, float envelope, double phase, float expected)
    {
        Assert.Equal(expected, WahEffect.Position(mode, pedal, sensitivity, envelope, phase), 3);
    }

    [Fact]
    public void ワウ_初期値と選択肢()
    {
        var wah = new WahEffect();
        Assert.Equal(WahEffect.Id, wah.TypeId);
        Assert.Equal("ワウ", wah.Name);
        Assert.Equal(WahEffect.ModeNames, wah.Parameters[0].Labels);
        Assert.Equal(WahEffect.PositionToFrequency(0.5f), wah.CurrentFrequency);
    }

    [Fact]
    public void ワウ_手動ペダルを踏むと高い音が強調される()
    {
        float[] input = Sine(2000, 0.2f);
        var up = new WahEffect();
        Set(up, "pedal", 0);
        var down = new WahEffect();
        Set(down, "pedal", 100);
        Assert.True(Rms(Run(down, input)) > Rms(Run(up, input)) * 2);
        Assert.Equal(2200f, down.CurrentFrequency, 1);
    }

    [Fact]
    public void ワウ_オートは大きい音で中心が上がる()
    {
        var quiet = new WahEffect();
        Set(quiet, "mode", 1);
        Run(quiet, Sine(440, 0.01f, 4800));
        var loud = new WahEffect();
        Set(loud, "mode", 1);
        Run(loud, Sine(440, 0.5f, 4800));
        Assert.True(loud.CurrentFrequency > quiet.CurrentFrequency * 2, $"quiet={quiet.CurrentFrequency} loud={loud.CurrentFrequency}");
    }

    [Fact]
    public void ワウ_ゆらしは時間とともに中心が動く()
    {
        var wah = new WahEffect();
        Set(wah, "mode", 2);
        Set(wah, "rate", 2);
        wah.Prepare(Rate, 1);
        var seen = new HashSet<float>();
        for (int i = 0; i < 20; i++)
        {
            wah.Process(new float[1200]);
            seen.Add(MathF.Round(wah.CurrentFrequency));
        }

        Assert.True(seen.Count > 5);
        Assert.True(seen.Max() > 1500 && seen.Min() < 600);
    }

    [Fact]
    public void ワウ_ミックス0は素通し_リセットで同じ結果()
    {
        float[] input = Sine(800, 0.3f, 4800, 2);
        var dry = new WahEffect();
        Set(dry, "mix", 0);
        Assert.Equal(input, Run(dry, input, channels: 2));

        var wah = new WahEffect();
        Set(wah, "mode", 2);
        float[] first = Run(wah, input, channels: 2);
        wah.Reset();
        float[] second = Run(wah, input, channels: 2);
        Assert.Equal(first, second);
    }

    // ───────────── ペダルボード ─────────────

    [Fact]
    public void ペダルボード_初期値_系統2つ_空なら素通し()
    {
        var board = new PedalboardEffect();
        Assert.Equal(PedalboardEffect.Id, board.TypeId);
        Assert.Equal("ペダルボード", board.Name);
        Assert.Equal(new[] { "A", "B" }, board.Branches.Select(b => b.Name));
        Assert.Same(board.Branches[0], board.A);
        Assert.Same(board.Branches[1], board.B);
        Assert.False(board.IsDual);
        float[] input = Sine(440, 0.3f, 480);
        Assert.Equal(input, Run(board, input));
    }

    [Fact]
    public void ペダルボード_直列はAのあとにB()
    {
        var board = new PedalboardEffect();
        board.A.Add(new MathPedal("add", 1, 1));
        board.B.Add(new MathPedal("mul", 0, 2));
        Assert.Equal(new[] { 2f, 4f }, Run(board, [0f, 1f]));
    }

    [Theory]
    [InlineData(0f, 2f)] // A だけ：x+1
    [InlineData(100f, 2f)] // B だけ：2x
    [InlineData(50f, 2f)]
    public void ペダルボード_デュアルは分けて混ぜる(float balance, float input)
    {
        var board = new PedalboardEffect();
        Set(board, "mode", 1);
        Set(board, "balance", balance);
        board.A.Add(new MathPedal("add", 1, 1));
        board.B.Add(new MathPedal("mul", 0, 2));
        Assert.True(board.IsDual);
        float b = balance / 100f;
        float expected = (input + 1) * (1 - b) + input * 2 * b;
        Assert.Equal(expected, Run(board, [input])[0], 4);
    }

    [Fact]
    public void ペダルボード_デュアルの作業用バッファは大きいブロックで作り直す()
    {
        var board = new PedalboardEffect();
        Set(board, "mode", 1);
        Set(board, "balance", 100);
        board.B.Add(new MathPedal("mul", 0, 2));
        board.Prepare(Rate, 1);
        float[] small = [1f];
        board.Process(small);
        float[] large = Enumerable.Repeat(1f, 100).ToArray();
        board.Process(large);
        float[] smallAgain = [3f];
        board.Process(smallAgain);
        Assert.Equal(2f, small[0]);
        Assert.All(large, v => Assert.Equal(2f, v));
        Assert.Equal(6f, smallAgain[0]);
    }

    [Fact]
    public void ペダルボード_出力で音量が変わる()
    {
        var board = new PedalboardEffect();
        Set(board, "output", 6);
        Assert.Equal(1.995f, Run(board, [1f])[0], 3);
    }

    [Fact]
    public void ペダルボード_残る長さは直列で合計_デュアルで最大()
    {
        var board = new PedalboardEffect();
        board.A.Add(new MathPedal("a", 0, 1, tail: 1));
        board.A.Add(new MathPedal("b", 0, 1, tail: 0.5) { Enabled = false });
        board.B.Add(new MathPedal("c", 0, 1, tail: 2));
        Assert.Equal(1, board.A.TailSeconds);
        Assert.Equal(3, board.TailSeconds);
        Set(board, "mode", 1);
        Assert.Equal(2, board.TailSeconds);
    }

    [Fact]
    public void ペダルボード_リセットは全ペダルに伝わる()
    {
        var board = new PedalboardEffect();
        var a = new MathPedal("a", 0, 1);
        var b = new MathPedal("b", 0, 1);
        board.A.Add(a);
        board.B.Add(b);
        board.Reset();
        Assert.Equal(1, a.ResetCount);
        Assert.Equal(1, b.ResetCount);
    }

    [Fact]
    public void ペダルボード_ペダルにできる種類はペダルボード以外()
    {
        Assert.DoesNotContain(PedalboardEffect.PedalTypes, t => t.TypeId == PedalboardEffect.Id);
        Assert.Equal(EffectFactory.Types.Count - 1, PedalboardEffect.PedalTypes.Count);
        Assert.False(PedalboardEffect.CanUseAsPedal(null));
        Assert.False(PedalboardEffect.CanUseAsPedal(PedalboardEffect.Id));
        Assert.True(PedalboardEffect.CanUseAsPedal(WahEffect.Id));
    }

    [Fact]
    public void 系統_追加_入れ子とnullは不可_変更を通知する()
    {
        var branch = new PedalBranch("A");
        int changed = 0;
        branch.Changed += (_, _) => changed++;
        var pedal = new MathPedal("x", 0, 1);
        branch.Add(pedal);
        Assert.Same(pedal, Assert.Single(branch.Pedals));
        Assert.Equal(1, changed);
        Assert.Throws<ArgumentException>(() => branch.Add(new PedalboardEffect()));
        Assert.Throws<ArgumentNullException>(() => branch.Add(null!));
        Assert.Equal(1, changed);
    }

    [Fact]
    public void 系統_取り外し_ないものはfalse()
    {
        var branch = new PedalBranch("A");
        var a = new MathPedal("a", 0, 1);
        var b = new MathPedal("b", 0, 1);
        branch.Add(a);
        branch.Add(b);
        Assert.True(branch.Remove(a));
        Assert.Equal(new IEffect[] { b }, branch.Pedals);
        Assert.False(branch.Remove(a));
    }

    // 判定条件 from<0 / from>=数 / to<0 / to>=数 / from==to のそれぞれが単独で真になる場合と、すべて偽の場合
    [Theory]
    [InlineData(-1, 0, false)]
    [InlineData(3, 0, false)]
    [InlineData(0, -1, false)]
    [InlineData(0, 3, false)]
    [InlineData(1, 1, false)]
    [InlineData(0, 2, true)]
    [InlineData(2, 0, true)]
    public void 系統_並べ替え(int from, int to, bool expected)
    {
        var branch = new PedalBranch("A");
        IEffect[] pedals = [new MathPedal("a", 0, 1), new MathPedal("b", 0, 1), new MathPedal("c", 0, 1)];
        branch.ReplaceAll(pedals);
        Assert.Equal(expected, branch.Move(from, to));
        if (expected)
        {
            Assert.Same(pedals[from], branch.Pedals[to]);
        }
        else
        {
            Assert.Equal(pedals, branch.Pedals);
        }
    }

    [Fact]
    public void 系統_まるごと入れ替えはペダルボードとnullを飛ばす()
    {
        var branch = new PedalBranch("B");
        var a = new MathPedal("a", 0, 1);
        branch.ReplaceAll([a, new PedalboardEffect(), null!]);
        Assert.Equal(new IEffect[] { a }, branch.Pedals);
        Assert.Throws<ArgumentNullException>(() => branch.ReplaceAll(null!));
    }

    [Fact]
    public void 写し_元と同じ並びと値で別のペダルを使う_並びが同じなら使い回す()
    {
        var original = new PedalboardEffect();
        var drive = new DistortionEffect();
        drive.Parameters[0].Value = 33;
        original.A.Add(drive);
        original.B.Add(new ChorusEffect { Enabled = false });
        original.B.Add(new MathPedal("unknown", 0, 2)); // ファクトリーで作れない種類は写さない

        var copy = new PedalboardEffect();
        copy.MirrorFrom(original);
        IEffect copiedDrive = Assert.Single(copy.A.Pedals);
        Assert.NotSame(drive, copiedDrive);
        Assert.IsType<DistortionEffect>(copiedDrive);
        Assert.Equal(33, copiedDrive.Parameters[0].Value);
        IEffect copiedChorus = Assert.Single(copy.B.Pedals);
        Assert.False(copiedChorus.Enabled);

        // 並びが同じなら同じ写しのまま、値だけ写す
        drive.Parameters[0].Value = 10;
        copy.MirrorFrom(original);
        Assert.Same(copiedDrive, copy.A.Pedals[0]);
        Assert.Equal(10, copiedDrive.Parameters[0].Value);

        // 並びが変わったら作り直す（残ったペダルの写しは使い回す）
        original.A.Add(new WahEffect());
        copy.MirrorFrom(original);
        Assert.Same(copiedDrive, copy.A.Pedals[0]);
        Assert.IsType<WahEffect>(copy.A.Pedals[1]);
        Assert.Throws<ArgumentNullException>(() => copy.MirrorFrom(null!));
    }

    [Fact]
    public void ファクトリー_ギター用の5種類を作れる()
    {
        Assert.IsType<AmpEffect>(EffectFactory.Create(AmpEffect.GuitarId));
        Assert.True(((AmpEffect)EffectFactory.Create(AmpEffect.BassId)).IsBass);
        Assert.IsType<CabinetEffect>(EffectFactory.Create(CabinetEffect.Id));
        Assert.IsType<WahEffect>(EffectFactory.Create(WahEffect.Id));
        Assert.IsType<PedalboardEffect>(EffectFactory.Create(PedalboardEffect.Id));
        foreach (string id in new[] { AmpEffect.GuitarId, AmpEffect.BassId, CabinetEffect.Id, WahEffect.Id, PedalboardEffect.Id })
        {
            IEffect e = EffectFactory.Create(id);
            Assert.Equal(EffectFactory.Types.Single(t => t.TypeId == id).Name, e.Name);
            Assert.Equal(e.Parameters.Count, e.Parameters.Select(p => p.Key).Distinct().Count());
            Assert.All(e.Parameters, p => Assert.InRange(p.Default, p.Min, p.Max));
            Assert.All(e.Parameters.Where(p => p.Labels is not null), p => Assert.Equal(p.Labels!.Count - 1, p.Max));
        }
    }
}
