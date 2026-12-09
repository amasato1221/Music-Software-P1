using MusicSoftware.Audio.Abstractions;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.AudioTracks;

/// <summary>
/// 音声トラック用の、音を出さない楽器。再生エンジンはトラックごとに楽器を持つ作りなので、
/// 音声トラックにはこれを渡し、クリップの音は再生エンジンが直接混ぜる。
/// </summary>
public sealed class SilentSynthesizer : ISynthesizer
{
    /// <summary>音色名</summary>
    public const string Label = "音声トラック";

    /// <inheritdoc />
    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

    /// <inheritdoc />
    public IReadOnlyList<string> PresetNames { get; } = new[] { Label };

    /// <inheritdoc />
    public string PresetName => Label;

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        buffer.Clear();
        return buffer.Length;
    }

    /// <inheritdoc />
    public void NoteOn(int note, float velocity)
    {
    }

    /// <inheritdoc />
    public void NoteOff(int note)
    {
    }

    /// <inheritdoc />
    public void AllNotesOff()
    {
    }

    /// <inheritdoc />
    public void SetPitchBend(float semitones)
    {
    }

    /// <inheritdoc />
    public void SetControl(int controller, float value)
    {
    }

    /// <inheritdoc />
    public void LoadPreset(string presetName)
    {
    }

    /// <inheritdoc />
    public void Dispose()
    {
    }
}
