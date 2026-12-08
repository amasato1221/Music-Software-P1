using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Sequencer.Export;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests.Fakes;

/// <summary>ノートの高さのサイン波を鳴らす偽の楽器（ラウドネスを測るテスト用。1音あたり振幅 Level）。</summary>
public sealed class SineSynth : ISynthesizer
{
    private readonly object _lock = new();
    private readonly Dictionary<int, double> _phases = new();

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

    public float Level { get; set; } = 0.1f;

    public string PresetName => "サイン";

    public IReadOnlyList<string> PresetNames { get; } = new[] { "サイン" };

    public bool Disposed { get; private set; }

    public void NoteOn(int note, float velocity)
    {
        lock (_lock)
        {
            _phases[note] = 0;
        }
    }

    public void NoteOff(int note)
    {
        lock (_lock)
        {
            _phases.Remove(note);
        }
    }

    public void AllNotesOff()
    {
        lock (_lock)
        {
            _phases.Clear();
        }
    }

    public void SetPitchBend(float semitones)
    {
    }

    public void SetControl(int controller, float value)
    {
    }

    public void LoadPreset(string presetName)
    {
    }

    public int Read(Span<float> buffer)
    {
        lock (_lock)
        {
            for (int i = 0; i + 1 < buffer.Length; i += 2)
            {
                double v = 0;
                foreach (int note in _phases.Keys.ToList())
                {
                    double freq = 440 * Math.Pow(2, (note - 69) / 12.0);
                    v += Math.Sin(_phases[note]) * Level;
                    _phases[note] += 2 * Math.PI * freq / 48000;
                }

                buffer[i] = (float)v;
                buffer[i + 1] = (float)v;
            }
        }

        return buffer.Length;
    }

    public void Dispose() => Disposed = true;
}

/// <summary>サイン波の楽器を作る。</summary>
public sealed class SineSynthFactory : ISynthesizerFactory
{
    public float Level { get; set; } = 0.1f;

    public List<SineSynth> Created { get; } = new();

    public ISynthesizer Create(string? presetName = null)
    {
        var synth = new SineSynth { Level = Level };
        lock (Created)
        {
            Created.Add(synth);
        }

        return synth;
    }
}

/// <summary>MP3 変換の偽物。WAV をそのまま写して呼び出しを記録する。</summary>
public sealed class FakeMp3Encoder : IMp3Encoder
{
    public bool IsAvailable { get; set; } = true;

    public bool Fail { get; set; }

    public List<(string Wav, string Mp3, int Bitrate, int Bits)> Calls { get; } = new();

    public void Encode(string wavPath, string mp3Path, int bitrateKbps)
    {
        int bits;
        using (var reader = new WaveFileReader(wavPath))
        {
            bits = reader.WaveFormat.BitsPerSample;
        }

        Calls.Add((wavPath, mp3Path, bitrateKbps, bits));

        // 本物（Media Foundation）と同じく、拡張子が .mp3 でなければ失敗する
        if (!string.Equals(Path.GetExtension(mp3Path), ".mp3", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("この拡張子用のシンク ライターを作成できません。");
        }

        if (Fail)
        {
            throw new IOException("変換に失敗");
        }

        File.Copy(wavPath, mp3Path, overwrite: true);
    }
}

/// <summary>同じスレッドで進捗を記録する。</summary>
public sealed class ListProgress : IProgress<double>
{
    public List<double> Values { get; } = new();

    public void Report(double value)
    {
        lock (Values)
        {
            Values.Add(value);
        }
    }
}

/// <summary>テスト用の信号を作る。</summary>
public static class Signals
{
    /// <summary>ステレオ（左右同じ）のサイン波。</summary>
    public static float[] Sine(double freq, double amplitude, double seconds, int rate = 48000)
    {
        int frames = (int)(seconds * rate);
        var data = new float[frames * 2];
        for (int i = 0; i < frames; i++)
        {
            float v = (float)(amplitude * Math.Sin(2 * Math.PI * freq * i / rate));
            data[2 * i] = v;
            data[(2 * i) + 1] = v;
        }

        return data;
    }
}
