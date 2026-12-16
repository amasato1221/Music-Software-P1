namespace MusicSoftware.ManualBuilder;

/// <summary>説明書の対象の OS。</summary>
public enum TargetPlatform
{
    /// <summary>Windows 版（WPF の画面）</summary>
    Windows,

    /// <summary>Mac 版（Avalonia の画面）</summary>
    Mac,
}

/// <summary>説明書を作れなかった（原稿・写真・引数の誤り、PDF の印刷の失敗）。メッセージは利用者向けの日本語。</summary>
public sealed class ManualException : Exception
{
    /// <summary>作成する。</summary>
    public ManualException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// コマンドラインの指定。
/// <c>--platform windows|mac</c>（必須）、<c>--source 原稿のフォルダ</c>（必須）、<c>--images 写真のフォルダ</c>（必須）、
/// <c>--version 版</c>、<c>--icon 表紙のアイコン(.svg)</c>、<c>--html 出力 HTML</c>、<c>--pdf 出力 PDF</c>、<c>--chrome Chrome の場所</c>。
/// <c>--html</c> と <c>--pdf</c> の少なくとも一方が必要。
/// </summary>
public sealed record ManualOptions
{
    /// <summary>対象の OS</summary>
    public TargetPlatform Platform { get; init; }

    /// <summary>原稿（*.md）のフォルダ</summary>
    public string SourceDir { get; init; } = string.Empty;

    /// <summary>画面写真（*.png と *.json）のフォルダ</summary>
    public string ImagesDir { get; init; } = string.Empty;

    /// <summary>表紙に出す版（例 0.14.0）。省略時は「開発中」</summary>
    public string Version { get; init; } = "開発中";

    /// <summary>表紙のアイコン（SVG）。省略可</summary>
    public string? IconPath { get; init; }

    /// <summary>HTML の出力先。省略可（PDF だけ作るときは一時ファイルを使う）</summary>
    public string? HtmlPath { get; init; }

    /// <summary>PDF の出力先。省略可（HTML だけ作る）</summary>
    public string? PdfPath { get; init; }

    /// <summary>Chrome の場所。省略時は決まった場所から探す</summary>
    public string? ChromePath { get; init; }

    /// <summary>引数を読む。誤りがあれば <see cref="ManualException"/>。</summary>
    public static ManualOptions Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < args.Count; i++)
        {
            string key = args[i];
            if (!Known.Contains(key))
            {
                throw new ManualException($"知らない指定です：{key}");
            }

            if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                throw new ManualException($"{key} の値がありません。");
            }

            values[key] = args[++i];
        }

        string platformName = Require(values, "--platform");
        if (!Platforms.TryGetValue(platformName, out TargetPlatform platform))
        {
            throw new ManualException($"--platform は windows か mac です：{platformName}");
        }

        var options = new ManualOptions
        {
            Platform = platform,
            SourceDir = Require(values, "--source"),
            ImagesDir = Require(values, "--images"),
            Version = values.GetValueOrDefault("--version", "開発中"),
            IconPath = values.GetValueOrDefault("--icon"),
            HtmlPath = values.GetValueOrDefault("--html"),
            PdfPath = values.GetValueOrDefault("--pdf"),
            ChromePath = values.GetValueOrDefault("--chrome"),
        };
        if (options.HtmlPath is null && options.PdfPath is null)
        {
            throw new ManualException("--html か --pdf のどちらかを指定してください。");
        }

        return options;
    }

    private static readonly Dictionary<string, TargetPlatform> Platforms = new(StringComparer.Ordinal)
    {
        ["windows"] = TargetPlatform.Windows,
        ["mac"] = TargetPlatform.Mac,
    };

    private static readonly HashSet<string> Known = new(StringComparer.Ordinal)
    {
        "--platform", "--source", "--images", "--version", "--icon", "--html", "--pdf", "--chrome",
    };

    private static string Require(Dictionary<string, string> values, string key) =>
        values.TryGetValue(key, out string? value) ? value : throw new ManualException($"{key} を指定してください。");
}
