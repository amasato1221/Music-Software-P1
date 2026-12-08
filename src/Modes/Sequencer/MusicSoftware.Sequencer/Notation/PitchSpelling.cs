using MusicSoftware.Sequencer.Harmony;

namespace MusicSoftware.Sequencer.Notation;

/// <summary>五線譜上の音名（幹音と変化）。</summary>
/// <param name="Step">幹音（0=C, 1=D, 2=E, 3=F, 4=G, 5=A, 6=B）</param>
/// <param name="Alter">変化（-1＝♭、0、+1＝♯）</param>
/// <param name="Octave">オクターブ（C4＝ノート番号60）</param>
public readonly record struct SpelledPitch(int Step, int Alter, int Octave)
{
    /// <summary>C0 を 0 として白鍵の段で数えた位置</summary>
    public int Diatonic => (Octave * 7) + Step;

    /// <summary>ノート番号</summary>
    public int Midi => ((Octave + 1) * 12) + KeySignature.NaturalPitch(Step) + Alter;
}

/// <summary>調号（シャープ・フラットの数）と、その調での変化。</summary>
public static class KeySignature
{
    private static readonly int[] Naturals = { 0, 2, 4, 5, 7, 9, 11 };

    // 長調の主音（0=C～11=B）→ 調号（＋はシャープの数、－はフラットの数）
    private static readonly int[] MajorFifths = { 0, -5, 2, -3, 4, -1, 6, 1, -4, 3, -2, 5 };

    // シャープが付く順（F C G D A E B）の幹音
    private static readonly int[] SharpOrder = { 3, 0, 4, 1, 5, 2, 6 };

    // フラットが付く順（B E A D G C F）の幹音
    private static readonly int[] FlatOrder = { 6, 2, 5, 1, 4, 0, 3 };

    /// <summary>幹音のピッチクラス（0=C～11=B）。</summary>
    public static int NaturalPitch(int step) => Naturals[((step % 7) + 7) % 7];

    /// <summary>短調系のスケールか（短3度を含み、長3度を含まない）。</summary>
    public static bool IsMinor(ScaleType scale)
    {
        ArgumentNullException.ThrowIfNull(scale);
        return scale.Intervals.Contains(3) && !scale.Intervals.Contains(4);
    }

    /// <summary>キーの調号を求める（短調系は平行調の長調の調号）。</summary>
    /// <param name="keyRoot">主音（0=C～11=B）</param>
    /// <param name="scale">スケール</param>
    public static int FifthsFor(int keyRoot, ScaleType scale)
    {
        int major = IsMinor(scale) ? keyRoot + 3 : keyRoot;
        return MajorFifths[Scales.Mod12(major)];
    }

    /// <summary>調号でその幹音に付く変化（-1、0、+1）。</summary>
    /// <param name="step">幹音（0=C～6=B）</param>
    /// <param name="fifths">調号（-7～7）</param>
    public static int AlterOf(int step, int fifths)
    {
        if (fifths > 0)
        {
            return Array.IndexOf(SharpOrder, step) < fifths ? 1 : 0;
        }

        if (fifths < 0)
        {
            return Array.IndexOf(FlatOrder, step) < -fifths ? -1 : 0;
        }

        return 0;
    }

    /// <summary>調号に書く幹音の並び（書く順）。</summary>
    public static IReadOnlyList<int> SignatureSteps(int fifths) =>
        fifths >= 0 ? SharpOrder.Take(fifths).ToArray() : FlatOrder.Take(-fifths).ToArray();
}

/// <summary>ノート番号を五線譜の音名に直す。</summary>
public static class PitchSpeller
{
    /// <summary>
    /// 音名を決める。調の音（調号どおり）→ 幹音 → シャープ系の調なら♯、フラット系の調なら♭ の順に選ぶ。
    /// </summary>
    /// <param name="note">ノート番号</param>
    /// <param name="fifths">調号</param>
    public static SpelledPitch Spell(int note, int fifths)
    {
        int pc = Scales.Mod12(note);
        for (int step = 0; step < 7; step++)
        {
            int alter = KeySignature.AlterOf(step, fifths);
            if (Scales.Mod12(KeySignature.NaturalPitch(step) + alter) == pc)
            {
                return Make(note, step, alter);
            }
        }

        for (int step = 0; step < 7; step++)
        {
            if (KeySignature.NaturalPitch(step) == pc)
            {
                return Make(note, step, 0);
            }
        }

        int wanted = fifths >= 0 ? Scales.Mod12(pc - 1) : Scales.Mod12(pc + 1);
        int found = Enumerable.Range(0, 7).First(s => KeySignature.NaturalPitch(s) == wanted);
        return Make(note, found, fifths >= 0 ? 1 : -1);
    }

    /// <summary>段の位置（白鍵の段）から、調号どおりのノート番号を求める。</summary>
    /// <param name="diatonic">C0 を 0 とした白鍵の段</param>
    /// <param name="fifths">調号</param>
    public static int ToMidi(int diatonic, int fifths)
    {
        int step = ((diatonic % 7) + 7) % 7;
        int octave = (int)Math.Floor(diatonic / 7.0);
        return new SpelledPitch(step, KeySignature.AlterOf(step, fifths), octave).Midi;
    }

    private static SpelledPitch Make(int note, int step, int alter)
    {
        int octave = ((note - KeySignature.NaturalPitch(step) - alter) / 12) - 1;
        return new SpelledPitch(step, alter, octave);
    }
}
