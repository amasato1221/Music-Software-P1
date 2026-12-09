using MusicSoftware.Core.Services;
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
    /// 曲にまだ音符が1つもないか（受け取ったテンポをそのまま使ってよいか）。
    /// 音声トラックなど音符以外の中身が増えたら、ここで判定に加える。
    /// </summary>
    public static bool IsEmpty(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return project.Tracks.All(t => t.Notes.Count == 0);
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
