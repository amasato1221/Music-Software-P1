using MusicSoftware.Audio.Music;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Accompaniment;

/// <summary>
/// 自動伴奏（バーチャル演奏者）。コードトラックのコード進行に合わせて、
/// ドラム・ベース・鍵盤・シンセのパートを普通の MIDI ノートとして作る（AI ではなく決まったルールで作る）。
/// <list type="bullet">
/// <item>ジャンルとスタイルでリズムの型を選び、コードの構成音を当てはめる</item>
/// <item>「激しさ」で手数（音の細かさ・フィル・ゴーストノート）、「強さ」で音の大きさを変える</item>
/// <item>乱数の種が同じなら、同じ結果になる（「別パターン」で種を変える）</item>
/// </list>
/// </summary>
public static class AccompanimentGenerator
{
    /// <summary>伴奏を作る。</summary>
    /// <param name="settings">設定（範囲外の値は直して使う）</param>
    /// <param name="chordTrack">コードトラック（読めないコード名は無視する）</param>
    /// <param name="numerator">拍子の分子（1以上）</param>
    /// <param name="ticksPerBeat">1拍のティック数（4以上）</param>
    /// <returns>作ったノート（位置順）。コードがなければ空</returns>
    public static IReadOnlyList<NoteEvent> Generate(AccompanimentSettings settings, IReadOnlyList<ChordRegion> chordTrack, int numerator, long ticksPerBeat)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(chordTrack);
        if (numerator < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(numerator));
        }

        if (ticksPerBeat < 4)
        {
            throw new ArgumentOutOfRangeException(nameof(ticksPerBeat));
        }

        var chords = new List<PlacedChord>();
        foreach (ChordRegion region in chordTrack.OrderBy(r => r.StartTick))
        {
            if (region.LengthTicks > 0 && ChordSymbol.TryParse(region.Name, out ChordSymbol? chord))
            {
                chords.Add(new PlacedChord(region.StartTick, region.EndTick, chord!));
            }
        }

        if (chords.Count == 0)
        {
            return Array.Empty<NoteEvent>();
        }

        var p = new Performance(AccompanimentCatalog.Normalize(settings), chords, numerator, ticksPerBeat);
        switch (p.Settings.Part)
        {
            case SessionPart.Drums:
                DrumWriter.Write(p);
                break;
            case SessionPart.Bass:
                BassWriter.Write(p);
                break;
            case SessionPart.Keys:
                KeysWriter.Write(p);
                break;
            default:
                SynthWriter.Write(p);
                break;
        }

        return p.Notes;
    }

    /// <summary>激しさ（0～1）を段階（0=シンプル、1=ふつう、2=手数多め）にする。</summary>
    public static int Level(double intensity) => intensity < 1.0 / 3 ? 0 : intensity < 2.0 / 3 ? 1 : 2;

    /// <summary>基準の強さに「強さ」のつまみ（0～1）を掛ける（0 で約半分、1 で 1.2 倍。1～127 に収める）。</summary>
    public static int Velocity(int baseVelocity, double loudness) =>
        Math.Clamp((int)Math.Round(baseVelocity * (0.5 + (0.7 * loudness))), 1, 127);

    /// <summary>ジャンルごとの音の長さの割合（短いほど歯切れがよい）。</summary>
    internal static double Gate(AccompanimentGenre genre) => genre switch
    {
        AccompanimentGenre.Rock => 0.9,
        AccompanimentGenre.Ballad => 1.0,
        AccompanimentGenre.Funk => 0.5,
        AccompanimentGenre.Edm => 0.45,
        _ => 0.85,
    };

    /// <summary>長さに割合を掛ける（1以上）。</summary>
    internal static long Scale(long length, double ratio) => Math.Max(1, (long)(length * ratio));

    /// <summary>
    /// コードの構成音（ベース音を除く。多いときは先の4音）を、low～high に収まる密集した並びにする。
    /// 転回形のうち平均の高さが center にいちばん近いものを選ぶ（前のコードから滑らかにつなぐため）。
    /// </summary>
    internal static int[] Voice(ChordSymbol chord, double center, int low, int high)
    {
        int[] pcs = chord.PitchClasses.Take(4).ToArray();
        int[]? best = null;
        double bestScore = double.MaxValue;
        for (int inversion = 0; inversion < pcs.Length; inversion++)
        {
            for (int octave = 0; octave <= 10; octave++)
            {
                int[] notes = Stack(pcs, inversion, (octave * 12) + pcs[inversion]);
                if (notes[0] < low || notes[^1] > high)
                {
                    continue;
                }

                double score = Math.Abs(notes.Average() - center);
                if (score < bestScore)
                {
                    best = notes;
                    bestScore = score;
                }
            }
        }

        // 範囲が狭すぎて収まらなければ、ルートを center 付近に置いた基本形
        return best ?? chord.GetNotes((int)center - ((int)center % 12) + chord.Root).ToArray();
    }

    /// <summary>ベースの音域（E1=28 ～ D#2=39）に音名を置く。</summary>
    internal static int BassNote(int pitchClass) => 28 + ((pitchClass - 4 + 12) % 12);

    /// <summary>コードの5度（なければ減5度・増5度、どれもなければ完全5度）の音程。</summary>
    internal static int FifthInterval(ChordSymbol chord) =>
        chord.Type.Intervals.Contains(7) ? 7 : chord.Type.Intervals.FirstOrDefault(i => i is 6 or 8, 7);

    /// <summary>コードの3度にあたる音程（2番目の構成音。なければ長3度）。</summary>
    internal static int ThirdInterval(ChordSymbol chord) =>
        chord.Type.Intervals.Count > 1 ? chord.Type.Intervals[1] : 4;

    /// <summary>音名を inversion 番目から順に、first から上へ積む。</summary>
    private static int[] Stack(int[] pcs, int inversion, int first)
    {
        var notes = new int[pcs.Length];
        notes[0] = first;
        for (int i = 1; i < pcs.Length; i++)
        {
            int pc = pcs[(inversion + i) % pcs.Length];
            int note = notes[i - 1] + 1;
            while (note % 12 != pc)
            {
                note++;
            }

            notes[i] = note;
        }

        return notes;
    }
}
