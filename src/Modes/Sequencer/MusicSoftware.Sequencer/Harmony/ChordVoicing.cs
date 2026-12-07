using MusicSoftware.Audio.Music;

namespace MusicSoftware.Sequencer.Harmony;

/// <summary>コードを実際のノートの並びにする（転回形つき）。</summary>
public static class ChordVoicing
{
    /// <summary>転回形の選択肢（0=基本形、1=第1転回形、2=第2転回形）</summary>
    public static IReadOnlyList<KeyValuePair<int, string>> Inversions { get; } = new[]
    {
        new KeyValuePair<int, string>(0, "基本形"),
        new KeyValuePair<int, string>(1, "第1転回形"),
        new KeyValuePair<int, string>(2, "第2転回形"),
    };

    /// <summary>
    /// コードの構成音のノート番号を返す（低い順、0～127 の範囲のものだけ）。
    /// 転回形は、低い音から順に1オクターブ上げる。分数コードはベースを指定しているため転回しない。
    /// </summary>
    /// <param name="chord">コード</param>
    /// <param name="rootNote">ルートのノート番号</param>
    /// <param name="inversion">転回（0～2。範囲外は丸める）</param>
    public static IReadOnlyList<int> GetNotes(ChordSymbol chord, int rootNote, int inversion)
    {
        ArgumentNullException.ThrowIfNull(chord);
        var notes = chord.GetNotes(rootNote).OrderBy(n => n).ToList();
        if (chord.Bass is null)
        {
            int count = Math.Min(Math.Clamp(inversion, 0, 2), notes.Count - 1);
            for (int i = 0; i < count; i++)
            {
                notes[i] += 12;
            }
        }

        return notes.Where(NoteUtil.IsValid).OrderBy(n => n).ToArray();
    }

    /// <summary>クリックした段と同じオクターブにルートを置いたときのルートのノート番号。</summary>
    public static int RootInOctaveOf(ChordSymbol chord, int clickedNote)
    {
        ArgumentNullException.ThrowIfNull(chord);
        return (clickedNote - Scales.Mod12(clickedNote)) + chord.Root;
    }
}
