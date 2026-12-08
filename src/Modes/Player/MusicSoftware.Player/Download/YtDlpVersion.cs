namespace MusicSoftware.Player.Download;

/// <summary>yt-dlp の版数（"2025.11.12" や "2025.11.12.234567"）の比べ方。</summary>
public static class YtDlpVersion
{
    /// <summary>
    /// 版数を比べる。a が新しければ正、同じなら0、古ければ負。読めない版数はどの版より古いとみなす。
    /// </summary>
    public static int Compare(string? a, string? b)
    {
        int[]? pa = Parse(a);
        int[]? pb = Parse(b);
        if (pa is null || pb is null)
        {
            return (pa is null ? 0 : 1) - (pb is null ? 0 : 1);
        }

        for (int i = 0; i < Math.Max(pa.Length, pb.Length); i++)
        {
            int x = i < pa.Length ? pa[i] : 0;
            int y = i < pb.Length ? pb[i] : 0;
            if (x != y)
            {
                return x.CompareTo(y);
            }
        }

        return 0;
    }

    /// <summary>数字を点で区切った版数を読む。読めなければ null。</summary>
    internal static int[]? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        string[] parts = text.Trim().Split('.');
        var numbers = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out numbers[i]))
            {
                return null;
            }
        }

        return numbers;
    }
}
