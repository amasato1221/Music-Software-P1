namespace MusicSoftware.Audio.Music;

/// <summary>ノート番号（MIDI ノート番号、60=C4）に関する計算。</summary>
public static class NoteUtil
{
    private static readonly string[] Names = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
    private static readonly bool[] Black = { false, true, false, true, false, false, true, false, true, false, true, false };

    /// <summary>ノート番号の最小値</summary>
    public const int MinNote = 0;

    /// <summary>ノート番号の最大値</summary>
    public const int MaxNote = 127;

    /// <summary>ノート番号から周波数 (Hz) を求める。A4（69）＝440Hz。</summary>
    public static double ToFrequency(double note) => 440.0 * Math.Pow(2, (note - 69) / 12.0);

    /// <summary>黒鍵かどうか。</summary>
    public static bool IsBlackKey(int note) => Black[Mod12(note)];

    /// <summary>音名（例 60 → "C4"、61 → "C#4"）。</summary>
    public static string ToName(int note) => Names[Mod12(note)] + ((int)Math.Floor(note / 12.0) - 1);

    /// <summary>範囲内のノート番号かどうか。</summary>
    public static bool IsValid(int note) => note >= MinNote && note <= MaxNote;

    /// <summary>
    /// 鍵盤の描画用：lowestNote から数えて何番目の白鍵か（黒鍵の場合は直前の白鍵の番号）。
    /// </summary>
    public static int WhiteKeyIndex(int note, int lowestNote)
    {
        int count = 0;
        for (int n = lowestNote; n < note; n++)
        {
            if (!IsBlackKey(n))
            {
                count++;
            }
        }

        return IsBlackKey(note) ? count - 1 : count;
    }

    private static int Mod12(int note) => ((note % 12) + 12) % 12;
}
