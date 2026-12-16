using MusicSoftware.Core.Services;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.IO;

/// <summary>
/// ほかのモードから受け取ったトラック（<see cref="ImportedTrack"/>）を、シーケンサーのトラックに変える。
/// </summary>
public static class ImportedTrackConverter
{
    /// <summary>音符にしたときの最小の長さ（ティック）</summary>
    public const long MinLengthTicks = 1;

    /// <summary>
    /// 曲にまだ音符も音声クリップも1つもないか（受け取ったテンポをそのまま使ってよいか）。
    /// 音符・クリップ以外の中身が増えたら、ここで判定に加える。
    /// </summary>
    public static bool IsEmpty(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return project.Tracks.All(t => t.Notes.Count == 0 && t.Clips.Count == 0);
    }

    /// <summary>
    /// 音声のままのトラックを、音声トラックとして追加する内容に変える（開始の拍をティックに。負なら 0。元のテンポはそのまま渡す）。
    /// </summary>
    /// <param name="source">受け取ったトラック</param>
    /// <param name="ticksPerQuarter">4分音符のティック数</param>
    public static AudioTrackSource ToAudioSource(AudioTrackImport source, int ticksPerQuarter)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ticksPerQuarter);
        long start = Math.Max(0, (long)Math.Round(source.StartBeat * ticksPerQuarter));
        return new AudioTrackSource(source.Name, source.FilePath, start, source.SourceTempo);
    }

    /// <summary>
    /// MIDI ノートのトラックを、シーケンサーのトラックに変える。
    /// 音色の希望がないドラムは内蔵キットにする。範囲外のノート番号・強さは端に寄せ、長さ0以下・位置が負の音符は捨てる。
    /// </summary>
    /// <param name="source">受け取ったトラック</param>
    /// <param name="ticksPerQuarter">4分音符のティック数</param>
    public static SequencerTrack ToTrack(NoteTrackImport source, int ticksPerQuarter)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ticksPerQuarter);

        string? preset = source.InstrumentPreset;
        if (source.IsDrum && preset is null)
        {
            preset = DrumLibrary.DefaultKitPreset;
        }

        var track = new SequencerTrack
        {
            Name = string.IsNullOrWhiteSpace(source.Name) ? "トラック" : source.Name.Trim(),
            InstrumentPreset = preset,
            IsDrum = source.IsDrum,
        };

        // 音量の希望があれば 0～1 に収めて使う（なければトラックの既定）
        if (source.Volume is { } volume)
        {
            track.Volume = (float)Math.Clamp(volume, 0, 1);
        }

        foreach (ImportedNote note in source.Notes)
        {
            if (note.StartBeat < 0 || note.LengthBeats <= 0)
            {
                continue;
            }

            long start = (long)Math.Round(note.StartBeat * ticksPerQuarter);
            long length = Math.Max(MinLengthTicks, (long)Math.Round(note.LengthBeats * ticksPerQuarter));
            track.Notes.Add(new NoteEvent
            {
                StartTick = start,
                LengthTicks = length,
                Note = Math.Clamp(note.Note, 0, 127),
                Velocity = Math.Clamp(note.Velocity, 1, 127),
            });
        }

        track.Notes.Sort((a, b) => a.StartTick != b.StartTick ? a.StartTick.CompareTo(b.StartTick) : a.Note.CompareTo(b.Note));
        return track;
    }
}
