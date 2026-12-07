using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Synthesis;
using NAudio.Wave;

namespace MusicSoftware.Audio.Tests;

/// <summary>CombinedSynthesizerFactory（シンセとサンプラーの音色をまとめる）のテスト。</summary>
public class CombinedSynthesizerTests
{
    /// <summary>呼ばれた操作を記録する楽器。</summary>
    private sealed class RecordingSynth(string source, IReadOnlyList<string> names, string? preset) : ISynthesizer
    {
        public List<string> Calls { get; } = new();

        public string Source => source;

        public bool Disposed { get; private set; }

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

        public IReadOnlyList<string> PresetNames => names;

        public string PresetName { get; private set; } = preset ?? string.Empty;

        public void NoteOn(int note, float velocity) => Calls.Add($"on{note}");

        public void NoteOff(int note) => Calls.Add($"off{note}");

        public void AllNotesOff() => Calls.Add("all");

        public void SetPitchBend(float semitones) => Calls.Add("bend");

        public void SetControl(int controller, float value) => Calls.Add($"cc{controller}");

        public void LoadPreset(string presetName)
        {
            Calls.Add("load");
            PresetName = presetName;
        }

        public int Read(Span<float> buffer)
        {
            buffer.Fill(source == "シンセ" ? 0.1f : 0.2f);
            return buffer.Length;
        }

        public void Dispose() => Disposed = true;
    }

    private sealed class Factory(string source, params string[] names) : ISynthesizerFactory
    {
        public List<RecordingSynth> Created { get; } = new();

        public ISynthesizer Create(string? presetName = null)
        {
            var synth = new RecordingSynth(source, names, presetName);
            Created.Add(synth);
            return synth;
        }
    }

    private readonly Factory _synth = new("シンセ", "ピアノ", "ベース");
    private readonly Factory _sampler = new("サンプラー", "サンプラー: ドラム (パッド)");

    private ISynthesizer Create(string? preset) => new CombinedSynthesizerFactory(new ISynthesizerFactory[] { _synth, _sampler }).Create(preset);

    [Fact]
    public void 作成元がnullか空なら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new CombinedSynthesizerFactory(null!));
        Assert.Throws<ArgumentException>(() => new CombinedSynthesizerFactory(Array.Empty<ISynthesizerFactory>()));
    }

    [Fact]
    public void 音色の一覧はすべての作成元をつなげたもの()
    {
        using ISynthesizer s = Create(null);
        Assert.Equal(new[] { "ピアノ", "ベース", "サンプラー: ドラム (パッド)" }, s.PresetNames);
        Assert.Equal(48000, s.WaveFormat.SampleRate);
    }

    [Theory]
    [InlineData(null, "シンセ")]
    [InlineData("不明", "シンセ")]
    [InlineData("ベース", "シンセ")]
    [InlineData("サンプラー: ドラム (パッド)", "サンプラー")]
    public void 音色名を持つ作成元で作る_なければ先頭(string? preset, string expected)
    {
        using ISynthesizer s = Create(preset);
        var buffer = new float[2];
        s.Read(buffer);
        Assert.Equal(expected == "シンセ" ? 0.1f : 0.2f, buffer[0]);
        Assert.Equal(preset ?? string.Empty, s.PresetName);
    }

    [Fact]
    public void 操作は中の楽器へ渡す()
    {
        using ISynthesizer s = Create("ピアノ");
        s.NoteOn(60, 1f);
        s.NoteOff(60);
        s.AllNotesOff();
        s.SetPitchBend(1);
        s.SetControl(7, 1);
        RecordingSynth inner = _synth.Created.Last(c => c.PresetName == "ピアノ");
        Assert.Equal(new[] { "on60", "off60", "all", "bend", "cc7" }, inner.Calls);
    }

    [Fact]
    public void 同じ作成元の音色なら中の楽器で切り替え_違えば作り直して古いものを破棄()
    {
        using ISynthesizer s = Create("ピアノ");
        RecordingSynth first = _synth.Created.Last(c => c.PresetName == "ピアノ");
        s.LoadPreset("ベース");
        Assert.Contains("load", first.Calls);
        Assert.Equal("ベース", s.PresetName);

        s.LoadPreset("サンプラー: ドラム (パッド)");
        Assert.True(first.Disposed);
        Assert.Equal("サンプラー: ドラム (パッド)", s.PresetName);
        var buffer = new float[2];
        s.Read(buffer);
        Assert.Equal(0.2f, buffer[0]);
    }

    [Fact]
    public void 破棄後は無音で_切り替えもしない_二重破棄は何もしない()
    {
        ISynthesizer s = Create("ピアノ");
        RecordingSynth inner = _synth.Created.Last(c => c.PresetName == "ピアノ");
        s.Dispose();
        s.Dispose();
        Assert.True(inner.Disposed);
        s.LoadPreset("サンプラー: ドラム (パッド)");
        Assert.Equal("ピアノ", s.PresetName);
        var buffer = new float[] { 1, 1 };
        Assert.Equal(2, s.Read(buffer));
        Assert.Equal(0f, buffer[0]);
    }
}
