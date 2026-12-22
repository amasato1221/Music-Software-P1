namespace MusicSoftware.Core.FileOpen;

/// <summary>
/// 2つ目に起動したアプリから、先に起動しているアプリへ渡す知らせの形式。
/// 版1: 1行目が見出し、2行目以降が開くファイル（1行1つ）。ファイルが0個なら「前に出す」だけの知らせ。
/// 版2: 1行目が見出し、2行目が「mode=&lt;モードID&gt;」、3行目以降が開くファイル。モードの指定があるときだけ版2で書く。
/// </summary>
public static class SingleInstanceMessage
{
    /// <summary>1行目の見出し（形式を変えたら版を上げる）</summary>
    public const string Header = "MSP1-OPEN/1";

    /// <summary>モードの指定付きの知らせの見出し（版2）</summary>
    public const string HeaderWithMode = "MSP1-OPEN/2";

    /// <summary>版2の2行目の頭</summary>
    private const string ModePrefix = "mode=";

    /// <summary>受け付ける長さの上限（文字数）</summary>
    public const int MaxLength = 1024 * 1024;

    /// <summary>受け付けるファイルの数の上限</summary>
    public const int MaxFiles = 1000;

    /// <summary>知らせを作る（版1）。</summary>
    public static string Encode(IReadOnlyList<string> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        return string.Join('\n', new[] { Header }.Concat(FileLines(files)));
    }

    /// <summary>知らせを作る。モードの指定があれば版2、なければ版1で書く。</summary>
    public static string EncodeRequest(LaunchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        string? mode = request.ModeId;
        if (string.IsNullOrWhiteSpace(mode) || mode.Contains('\n') || mode.Contains('\r'))
        {
            return Encode(request.Files);
        }

        return string.Join('\n', new[] { HeaderWithMode, ModePrefix + mode }.Concat(FileLines(request.Files)));
    }

    private static IEnumerable<string> FileLines(IReadOnlyList<string> files) =>
        files.Where(f => !string.IsNullOrWhiteSpace(f) && !f.Contains('\n') && !f.Contains('\r')).Take(MaxFiles);

    /// <summary>知らせを読み、開くファイルだけを返す。形式が違えば null。</summary>
    public static IReadOnlyList<string>? Decode(string? text) => DecodeRequest(text)?.Files;

    /// <summary>知らせを読む（版1・版2）。形式が違えば null。</summary>
    public static LaunchRequest? DecodeRequest(string? text)
    {
        if (text is null || text.Length > MaxLength)
        {
            return null;
        }

        string[] lines = text.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');
        if (lines[0] == Header)
        {
            return new LaunchRequest(FilesFrom(lines, 1), null);
        }

        if (lines[0] == HeaderWithMode && lines.Length > 1 && lines[1].StartsWith(ModePrefix, StringComparison.Ordinal))
        {
            return new LaunchRequest(FilesFrom(lines, 2), LaunchArguments.NormalizeModeId(lines[1][ModePrefix.Length..]));
        }

        return null;
    }

    private static string[] FilesFrom(string[] lines, int start) =>
        lines.Skip(start).Where(l => l.Length > 0).Take(MaxFiles).ToArray();
}
