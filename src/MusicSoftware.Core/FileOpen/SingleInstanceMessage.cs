namespace MusicSoftware.Core.FileOpen;

/// <summary>
/// 2つ目に起動したアプリから、先に起動しているアプリへ渡す知らせの形式。
/// 1行目が見出し、2行目以降が開くファイル（1行1つ）。ファイルが0個なら「前に出す」だけの知らせ。
/// </summary>
public static class SingleInstanceMessage
{
    /// <summary>1行目の見出し（形式を変えたら版を上げる）</summary>
    public const string Header = "MSP1-OPEN/1";

    /// <summary>受け付ける長さの上限（文字数）</summary>
    public const int MaxLength = 1024 * 1024;

    /// <summary>受け付けるファイルの数の上限</summary>
    public const int MaxFiles = 1000;

    /// <summary>知らせを作る。</summary>
    public static string Encode(IReadOnlyList<string> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        IEnumerable<string> lines = files.Where(f => !string.IsNullOrWhiteSpace(f) && !f.Contains('\n') && !f.Contains('\r'));
        return string.Join('\n', new[] { Header }.Concat(lines.Take(MaxFiles)));
    }

    /// <summary>知らせを読む。形式が違えば null。</summary>
    public static IReadOnlyList<string>? Decode(string? text)
    {
        if (text is null || text.Length > MaxLength)
        {
            return null;
        }

        string[] lines = text.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');
        if (lines[0] != Header)
        {
            return null;
        }

        return lines.Skip(1).Where(l => l.Length > 0).Take(MaxFiles).ToArray();
    }
}
