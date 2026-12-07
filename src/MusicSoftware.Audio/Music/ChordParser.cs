namespace MusicSoftware.Audio.Music;

/// <summary>
/// コード名の解析。「ルート（A～G）＋変化記号（# ♯ b ♭、0～1個）＋種類の記号＋（/ベース音）」の形を読む。
/// 前後の空白は無視する。種類の記号は <see cref="ChordType.Aliases"/> のどれか。
/// </summary>
internal static class ChordParser
{
    /// <summary>読み取る。読めなければ null。</summary>
    public static ChordSymbol? Parse(string? text)
    {
        string s = (text ?? string.Empty).Trim();
        int slash = s.LastIndexOf('/');
        int? bass = null;
        if (slash >= 0)
        {
            // 分数コード：/ の後ろはベース音だけ
            int bassEnd = ReadNoteName(s, slash + 1, out int bassPc);
            if (bassEnd < 0 || bassEnd != s.Length)
            {
                return null;
            }

            bass = bassPc;
            s = s[..slash];
        }

        int end = ReadNoteName(s, 0, out int root);
        if (end < 0)
        {
            return null;
        }

        ChordType? type = ChordTypes.FindBySymbol(s[end..]);
        return type is null ? null : new ChordSymbol(root, type, bass);
    }

    /// <summary>
    /// start の位置から音名（例 "C"、"F#"、"Bb"）を読む。
    /// </summary>
    /// <returns>読んだ後ろの位置。音名でなければ -1</returns>
    internal static int ReadNoteName(string s, int start, out int pitchClass)
    {
        pitchClass = 0;
        if (start >= s.Length)
        {
            return -1;
        }

        int letter = "CDEFGAB".IndexOf(char.ToUpperInvariant(s[start]));
        if (letter < 0)
        {
            return -1;
        }

        pitchClass = new[] { 0, 2, 4, 5, 7, 9, 11 }[letter];
        int pos = start + 1;
        if (pos < s.Length)
        {
            char c = s[pos];
            if (c == '#' || c == '♯')
            {
                pitchClass++;
                pos++;
            }
            else if (c == 'b' || c == '♭')
            {
                pitchClass--;
                pos++;
            }
        }

        pitchClass = ChordSymbol.Mod12(pitchClass);
        return pos;
    }
}
