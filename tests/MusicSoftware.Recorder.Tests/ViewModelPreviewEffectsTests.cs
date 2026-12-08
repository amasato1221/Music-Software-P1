using MusicSoftware.Core.Modes;
using MusicSoftware.Recorder.Effects;
using MusicSoftware.Recorder.ViewModels;
using NAudio.Wave;

namespace MusicSoftware.Recorder.Tests;

/// <summary>
/// RecorderViewModel：「エフェクトをかけて試聴」と、各エフェクトのつまみがモニターの音に効くことの確認。
/// </summary>
public class ViewModelPreviewEffectsTests : ViewModelTestBase
{
    /// <summary>エフェクトをディストーション（ドライブ最大・ミックス100%）1つだけにする。</summary>
    private static void UseOnlyDistortion(RecorderViewModel vm)
    {
        foreach (EffectViewModel e in vm.Effects.ToList())
        {
            vm.RemoveEffectCommand.Execute(e);
        }

        vm.SelectedEffectType = vm.EffectTypes.Single(t => t.TypeId == DistortionEffect.Id);
        vm.AddEffectCommand.Execute(null);
        vm.Effects[0].Parameters.Single(p => p.Parameter.Key == "drive").Value = 40;
    }

    private static float[] ReadSource(ISampleProvider source, int count)
    {
        var buffer = new float[count];
        int read = source.Read(buffer);
        return buffer[..read];
    }

    [Fact]
    public void 試聴のエフェクト_既定はON_切り替えると保存され_同じ値なら何もしない()
    {
        using RecorderViewModel vm = Create();
        Assert.True(vm.PreviewWithEffects);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.PreviewWithEffects = true;    // 同じ値
        Assert.Empty(changed);
        vm.PreviewWithEffects = false;
        Assert.Equal(nameof(RecorderViewModel.PreviewWithEffects), Assert.Single(changed));
        vm.SaveState();
        Assert.False(Env.Settings.Load<RecorderSettings>(ModeIds.Recorder).PreviewWithEffects);

        using RecorderViewModel again = Create();   // 保存した値を読み込む
        Assert.False(again.PreviewWithEffects);
    }

    [Fact]
    public void 試聴_ONならエフェクトがかかり_試聴中にOFFにすると素通し_ファイルは変わらない()
    {
        string path = MakeWav("a.wav", 4800);
        byte[] before = File.ReadAllBytes(path);
        using RecorderViewModel vm = Create();
        vm.Activate();
        UseOnlyDistortion(vm);
        Select(vm, "a.wav");
        vm.PlayRecordingCommand.Execute(null);
        ISampleProvider source = Env.Output.Sources["録音の試聴"];

        var dry = TestAudio.ReadWav(path).Samples;
        float[] wet = ReadSource(source, 2000);
        Assert.True(wet.Zip(dry).Max(x => Math.Abs(x.First - x.Second)) > 0.1f);   // 歪んでいる

        vm.PreviewWithEffects = false;   // 試聴中に OFF
        float[] plain = ReadSource(source, 2000);
        for (int i = 0; i < plain.Length; i++)
        {
            Assert.Equal(dry[2000 + i], plain[i], 4);
        }

        vm.StopPreview();
        Assert.Equal(before, File.ReadAllBytes(path));   // 録音ファイルそのものは変えない
    }

    [Fact]
    public void 試聴_OFFで始めると素通し()
    {
        string path = MakeWav("a.wav", 4800);
        using RecorderViewModel vm = Create();
        vm.Activate();
        UseOnlyDistortion(vm);
        vm.PreviewWithEffects = false;
        Select(vm, "a.wav");
        vm.PlayRecordingCommand.Execute(null);
        float[] plain = ReadSource(Env.Output.Sources["録音の試聴"], 2000);
        var dry = TestAudio.ReadWav(path).Samples;
        for (int i = 0; i < plain.Length; i++)
        {
            Assert.Equal(dry[i], plain[i], 4);
        }
    }

    // ── 各エフェクトのつまみがモニターの音に効くか（実際の画面と同じ経路で、最小と最大の出力を比べる） ──

    /// <summary>既定のモードでは効かないつまみ（ワウのオート／ゆらし用、空のペダルボードのつなぎ方・Bの割合）</summary>
    private static readonly HashSet<(string, string)> ModeOnlyParameters =
    [
        ("wah", "sensitivity"),
        ("wah", "rate"),
        ("pedalboard", "mode"),
        ("pedalboard", "balance"),
    ];

    public static TheoryData<string, string> AllParameters()
    {
        var data = new TheoryData<string, string>();
        foreach (EffectTypeInfo type in EffectFactory.Types)
        {
            foreach (EffectParameter p in EffectFactory.Create(type.TypeId).Parameters)
            {
                // 特定のモードでだけ効くつまみは、既定のモードでは音が変わらないので除く（GuitarEffectTests で個別に確かめる）
                if (!ModeOnlyParameters.Contains((type.TypeId, p.Key)))
                {
                    data.Add(type.TypeId, p.Key);
                }
            }
        }

        return data;
    }

    /// <summary>0.25秒ごとに 大きい音／無音／小さい音／無音 をくり返す2秒の入力（既定は 440Hz）。</summary>
    private static float[] TestSignal(int rate, int channels, double frequency = 440)
    {
        int frames = rate * 2;
        var s = new float[frames * channels];
        for (int f = 0; f < frames; f++)
        {
            double t = (double)f / rate;
            int segment = (int)(t / 0.25);
            float amp = segment % 2 == 1 ? 0 : (segment % 4 == 0 ? 0.8f : 0.05f);
            float v = (float)(amp * Math.Sin(2 * Math.PI * frequency * t));
            for (int c = 0; c < channels; c++)
            {
                s[f * channels + c] = v;
            }
        }

        return s;
    }

    /// <summary>エフェクト1つだけでモニターし、出力を集める。key が null なら初期値のまま。</summary>
    private static float[] Monitor(string typeId, string? key, float value, bool enabled, double frequency = 440)
    {
        using var env = new TestEnvironment();
        using var vm = new RecorderViewModel(env.Context, env.Platform);
        foreach (EffectViewModel e in vm.Effects.ToList())
        {
            vm.RemoveEffectCommand.Execute(e);
        }

        vm.SelectedEffectType = vm.EffectTypes.Single(t => t.TypeId == typeId);
        vm.AddEffectCommand.Execute(null);
        EffectViewModel effect = vm.Effects.Single();
        effect.Enabled = enabled;
        if (key is not null)
        {
            // EQ の周波数・Q は、その帯域の増減が 0dB だと音が変わらない（正しい動作）ので、先に増減を上げておく
            string? gainKey = key.EndsWith(".freq", StringComparison.Ordinal) || key.EndsWith(".q", StringComparison.Ordinal)
                ? key[..key.IndexOf('.')] + ".gain"
                : null;
            if (typeId == EqEffect.Id && gainKey is not null)
            {
                effect.Parameters.Single(p => p.Parameter.Key == gainKey).Value = 12;
            }

            effect.Parameters.Single(p => p.Parameter.Key == key).Value = value;   // つまみを回したのと同じ
        }

        env.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.ToggleMonitorCommand.Execute(null);
        ISampleProvider source = env.Output.Sources["録音モニター"];
        WaveFormat format = env.Input.CurrentFormat!;
        float[] signal = TestSignal(format.SampleRate, format.Channels, frequency);
        int block = format.SampleRate / 100 * format.Channels;
        var result = new List<float>();
        var buffer = new float[block];
        for (int i = 0; i + block <= signal.Length; i += block)
        {
            env.Input.Raise(signal[i..(i + block)]);
            source.Read(buffer);
            result.AddRange(buffer);
        }

        return result.ToArray();
    }

    private static double DiffRms(float[] a, float[] b)
    {
        double sum = 0;
        for (int i = 0; i < a.Length; i++)
        {
            double d = a[i] - b[i];
            sum += d * d;
        }

        return Math.Sqrt(sum / a.Length);
    }

    [Theory]
    [MemberData(nameof(AllParameters))]
    public void モニター_各つまみを最小と最大にすると出力が変わる(string typeId, string key)
    {
        EffectParameter p = EffectFactory.Create(typeId).Parameters.Single(x => x.Key == key);
        // 自動ピッチ補正は音程がずれた音でないと直す所がないので、A4 より少し高い 450Hz を入れる
        double frequency = typeId == PitchCorrectionEffect.Id ? 450 : 440;
        float[] low = Monitor(typeId, key, p.Min, enabled: true, frequency);
        float[] high = Monitor(typeId, key, p.Max, enabled: true, frequency);
        Assert.True(DiffRms(low, high) > 0.003, $"{typeId}.{key} の差が小さすぎます: {DiffRms(low, high)}");
    }

    [Theory]
    [MemberData(nameof(AllParameters))]
    public void モニター_OFFのエフェクトはつまみを回しても素通し(string typeId, string key)
    {
        EffectParameter p = EffectFactory.Create(typeId).Parameters.Single(x => x.Key == key);
        float[] low = Monitor(typeId, key, p.Min, enabled: false);
        float[] high = Monitor(typeId, key, p.Max, enabled: false);
        Assert.Equal(0, DiffRms(low, high));
    }
}
