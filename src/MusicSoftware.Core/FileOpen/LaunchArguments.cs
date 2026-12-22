namespace MusicSoftware.Core.FileOpen;

/// <summary>起動時の引数・二重起動の知らせで渡された「開く」頼み。</summary>
/// <param name="Files">開くファイル（絶対パス）</param>
/// <param name="ModeId">開くモードの指定（「--mode recorder」など。指定がなければ null）</param>
public sealed record LaunchRequest(IReadOnlyList<string> Files, string? ModeId)
{
    /// <summary>何も開かない頼み</summary>
    public static LaunchRequest Empty { get; } = new(Array.Empty<string>(), null);
}

/// <summary>
/// 起動時の引数から、開くファイルとモードの指定を取り出す。
/// 「--」で始まる引数（Velopack の --veloapp-install など）と、Mac の古い起動で付く「-psn_」で始まる引数は除く。
/// 「--mode &lt;モードID&gt;」「--mode=&lt;モードID&gt;」は開くモードの指定として読む（DJ1 から録音を「録音・エフェクト」で開くときなど）。
/// </summary>
public static class LaunchArguments
{
    /// <summary>モードを指定するオプションの名前</summary>
    public const string ModeOption = "--mode";

    /// <summary>引数からファイルの場所を取り出す（絶対パスにし、同じものは1つにまとめる）。</summary>
    /// <param name="args">起動時の引数（null なら空とみなす）</param>
    /// <param name="baseDirectory">相対パスの基準（null なら今のフォルダ）</param>
    public static IReadOnlyList<string> GetFiles(IEnumerable<string?>? args, string? baseDirectory = null) =>
        Parse(args, baseDirectory).Files;

    /// <summary>引数から開くファイルとモードの指定を取り出す。モードの指定が2つ以上あれば後のものを使う。</summary>
    /// <param name="args">起動時の引数（null なら空とみなす）</param>
    /// <param name="baseDirectory">相対パスの基準（null なら今のフォルダ）</param>
    public static LaunchRequest Parse(IEnumerable<string?>? args, string? baseDirectory = null)
    {
        var files = new List<string>();
        string? modeId = null;
        if (args is null)
        {
            return new LaunchRequest(files, modeId);
        }

        string?[] list = args.ToArray();
        for (int i = 0; i < list.Length; i++)
        {
            string? arg = list[i];
            if (string.IsNullOrWhiteSpace(arg))
            {
                continue;
            }

            if (arg == ModeOption)
            {
                // 次の引数が値（オプションや空なら値なしとして読み飛ばさない）
                string? next = i + 1 < list.Length ? list[i + 1] : null;
                if (!string.IsNullOrWhiteSpace(next) && !IsOption(next))
                {
                    modeId = NormalizeModeId(next);
                    i++;
                }

                continue;
            }

            if (arg.StartsWith(ModeOption + "=", StringComparison.Ordinal))
            {
                modeId = NormalizeModeId(arg[(ModeOption.Length + 1)..]);
                continue;
            }

            if (IsOption(arg))
            {
                continue;
            }

            string? full = ToFullPath(arg.Trim().Trim('"'), baseDirectory);
            if (full is not null && !files.Contains(full, StringComparer.OrdinalIgnoreCase))
            {
                files.Add(full);
            }
        }

        return new LaunchRequest(files, modeId);
    }

    /// <summary>モードIDを小文字にそろえる。空なら null。</summary>
    internal static string? NormalizeModeId(string value)
    {
        string trimmed = value.Trim().Trim('"').Trim();
        return trimmed.Length == 0 ? null : trimmed.ToLowerInvariant();
    }

    /// <summary>ファイルではない引数（オプション）か。</summary>
    internal static bool IsOption(string arg) =>
        arg.StartsWith("--", StringComparison.Ordinal) || arg.StartsWith("-psn_", StringComparison.Ordinal);

    /// <summary>絶対パスにする。パスとして正しくなければ null。</summary>
    internal static string? ToFullPath(string path, string? baseDirectory)
    {
        if (path.Length == 0)
        {
            return null;
        }

        try
        {
            return baseDirectory is null ? Path.GetFullPath(path) : Path.GetFullPath(path, baseDirectory);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}
