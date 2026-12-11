using MusicSoftware.Audio.SoundFonts;
using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.IO;

/// <summary>
/// ようこそ画面の「サンプル曲を開く」で開く短い曲（Issue #108）。
/// 同梱の CC0 ドラム（チャンネルラックの3行）と GM 音源（ピアノ・ベース・フルート）で鳴らす 8 小節。
/// ファイルを同梱せずにここで組み立てるため、.msproj の形式が変わっても常に今の形式で開ける。
/// </summary>
public static class SampleSong
{
    /// <summary>曲の名前（ステータスバーなどに出す）</summary>
    public const string Name = "サンプル曲";

    /// <summary>テンポ（BPM）</summary>
    public const double Tempo = 100;

    /// <summary>小節数</summary>
    public const int Bars = 8;

    /// <summary>コード進行（1小節に1つ、4小節をくり返す）</summary>
    public static IReadOnlyList<string> Progression { get; } = new[] { "C", "G", "Am", "F" };

    private const int Q = SequencerProject.Ppq;       // 4分音符
    private const int E = Q / 2;                     // 8分音符
    private const int S = Q / 4;                     // 16分音符
    private const int Bar = Q * 4;                   // 1小節（4/4）

    // コードごとの和音（ピアノ、4オクターブ目あたり）とベースの根音
    private static readonly int[][] Voicings = { new[] { 60, 64, 67 }, new[] { 59, 62, 67 }, new[] { 60, 64, 69 }, new[] { 60, 65, 69 } };
    private static readonly int[] Roots = { 48, 43, 45, 41 };

    // メロディ（後半の4小節）：(小節内の位置, 長さ, ノート番号)
    private static readonly (int Start, int Length, int Note)[][] Melody =
    {
        new[] { (0, Q, 76), (Q, Q, 74), (Q * 2, Q, 72), (Q * 3, Q, 74) },
        new[] { (0, Q * 2, 74), (Q * 2, Q * 2, 71) },
        new[] { (0, Q, 72), (Q, Q, 76), (Q * 2, Q, 81), (Q * 3, Q, 79) },
        new[] { (0, Q * 2, 77), (Q * 2, Q * 2, 76) },
    };

    /// <summary>サンプル曲を作る（呼ぶたびに新しいもの）。</summary>
    public static SequencerProject Create()
    {
        var project = new SequencerProject
        {
            Tempo = Tempo,
            Loop = new LoopRange { Enabled = false, StartTick = 0, EndTick = Bar * Bars },
        };

        SequencerTrack kick = DrumRow(36);
        SequencerTrack snare = DrumRow(38);
        SequencerTrack hiHat = DrumRow(42);
        var piano = new SequencerTrack { Name = "ピアノ", InstrumentPreset = GmPresets.MelodicName(0), Volume = 0.7f };
        var bass = new SequencerTrack { Name = "ベース", InstrumentPreset = GmPresets.MelodicName(33), Volume = 0.8f };
        var melody = new SequencerTrack { Name = "メロディ", InstrumentPreset = GmPresets.MelodicName(73), Volume = 0.7f };

        for (int bar = 0; bar < Bars; bar++)
        {
            long top = (long)bar * Bar;
            int chord = bar % Progression.Count;
            project.ChordTrack.Add(new ChordRegion(top, Bar, Progression[chord]));

            // ドラム：キックは1・3拍、スネアは2・4拍、ハイハットは8分音符（表を強く）
            kick.Notes.Add(new NoteEvent(top, S, 36, 110));
            kick.Notes.Add(new NoteEvent(top + (Q * 2), S, 36, 110));
            snare.Notes.Add(new NoteEvent(top + Q, S, 38, 100));
            snare.Notes.Add(new NoteEvent(top + (Q * 3), S, 38, 100));
            for (int step = 0; step < 8; step++)
            {
                hiHat.Notes.Add(new NoteEvent(top + ((long)step * E), S, 42, step % 2 == 0 ? 80 : 60));
            }

            // ピアノ：全音符の和音、ベース：4分音符の根音
            foreach (int note in Voicings[chord])
            {
                piano.Notes.Add(new NoteEvent(top, Bar, note, 70));
            }

            for (int beat = 0; beat < 4; beat++)
            {
                bass.Notes.Add(new NoteEvent(top + ((long)beat * Q), Q - S, Roots[chord], 90));
            }

            // メロディは後半の4小節だけ
            if (bar >= Bars - Melody.Length)
            {
                foreach ((int start, int length, int note) in Melody[bar - (Bars - Melody.Length)])
                {
                    melody.Notes.Add(new NoteEvent(top + start, length, note, 90));
                }
            }
        }

        project.Tracks.AddRange(new[] { kick, snare, hiHat, piano, bass, melody });
        return project;
    }

    /// <summary>内蔵ドラム（スタンダード）の音1つをチャンネルラックの行にする（ステップ入力の「＋」で足す行と同じ形）。</summary>
    private static SequencerTrack DrumRow(int note) => new()
    {
        Name = DrumMap.NameOf(note),
        IsDrum = true,
        InstrumentPreset = DrumLibrary.DefaultKitPreset,
        StepNote = note,
    };
}
