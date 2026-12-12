using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Markdig;

namespace MusicSoftware.ManualBuilder;

/// <summary>作った説明書（HTML）と、作るときの警告。</summary>
public sealed record ManualResult(string Html, IReadOnlyList<string> Warnings);

/// <summary>目次の 1 行。</summary>
public sealed record TocEntry(int Level, string Id, string Html);

/// <summary>
/// 原稿のフォルダの *.md を名前の順に読み、1 つの HTML（表紙・目次・本文）にする。
/// 原稿の決まり（docs/説明書/README.md）：
/// <list type="bullet">
/// <item><c>::: include パス</c>：ほかの Markdown（docs/使い方/ のページ）を差し込む。先頭の「# 見出し」の行は除く。</item>
/// <item><c>::: windows</c> / <c>::: mac</c>：OS ごとの書き分け（<see cref="PlatformText"/>）。</item>
/// <item><c>::: screen 名前 見出し</c>：画面写真と番号の枠（<see cref="ScreenFigure"/>）。</item>
/// <item><c>::: versions ファイル名</c>：版ごとの機能の一覧表（<see cref="VersionMatrix"/>）。</item>
/// </list>
/// 「#」の見出しは章として新しいページから始め、「#」「##」を目次に載せる。
/// </summary>
public static partial class ManualDocument
{
    /// <summary>説明書の題名</summary>
    public const string Title = "Music Software P1 説明書";

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UsePipeTables().Build();

    /// <summary>説明書の HTML を作る。</summary>
    /// <param name="options">指定</param>
    /// <param name="today">表紙に出す作成日</param>
    public static ManualResult Build(ManualOptions options, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!Directory.Exists(options.SourceDir))
        {
            throw new ManualException($"原稿のフォルダがありません：{options.SourceDir}");
        }

        string[] files = Directory.GetFiles(options.SourceDir, "*.md")
            .Where(f => !string.Equals(Path.GetFileName(f), "README.md", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (files.Length == 0)
        {
            throw new ManualException($"原稿（*.md）がありません：{options.SourceDir}");
        }

        var store = new ShotStore(options.ImagesDir);
        var warnings = new List<string>();
        var body = new StringBuilder();
        foreach (string file in files)
        {
            string name = Path.GetFileName(file);
            string text = ExpandIncludes(File.ReadAllText(file), Path.GetDirectoryName(file)!, name);
            text = VersionMatrix.Expand(text, Path.GetDirectoryName(file)!, options.Platform, options.Version, name);
            text = PlatformText.Apply(text, options.Platform, options.Version, name);
            text = ExpandScreens(text, store, warnings, name);
            body.Append(Markdown.ToHtml(text, Pipeline));
        }

        (string html, IReadOnlyList<TocEntry> toc) = AddHeadingIds(body.ToString());
        string? icon = null;
        if (options.IconPath is not null)
        {
            icon = File.Exists(options.IconPath) ? File.ReadAllText(options.IconPath) : throw new ManualException($"表紙のアイコンがありません：{options.IconPath}");
        }

        return new ManualResult(Page(options, today, icon, toc, html), warnings);
    }

    /// <summary><c>::: include パス</c> の行を、そのファイルの中身（先頭の「# 見出し」の行を除く）に置き換える。</summary>
    public static string ExpandIncludes(string markdown, string baseDir, string source)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var output = new StringBuilder();
        foreach (string line in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            string trimmed = line.Trim();
            if (!trimmed.StartsWith("::: include", StringComparison.Ordinal))
            {
                output.Append(line).Append('\n');
                continue;
            }

            string relative = trimmed["::: include".Length..].Trim();
            string path = Path.GetFullPath(Path.Combine(baseDir, relative));
            if (!File.Exists(path))
            {
                throw new ManualException($"{source}：差し込むファイルがありません：{relative}");
            }

            output.Append(DropFirstTitle(File.ReadAllText(path))).Append('\n');
        }

        return output.ToString();
    }

    /// <summary>先頭の「# 見出し」の行（その前の空行も）を除く。なければそのまま。</summary>
    public static string DropFirstTitle(string markdown)
    {
        string[] lines = markdown.ReplaceLineEndings("\n").Split('\n');
        int first = Array.FindIndex(lines, l => l.Trim().Length > 0);
        if (first >= 0 && lines[first].StartsWith("# ", StringComparison.Ordinal))
        {
            return string.Join('\n', lines.Skip(first + 1));
        }

        return markdown;
    }

    /// <summary><c>::: screen</c> ～ <c>:::</c> を写真の HTML に置き換える。知らない <c>:::</c> の指定はエラー。</summary>
    public static string ExpandScreens(string markdown, ShotStore store, ICollection<string> warnings, string source)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        ArgumentNullException.ThrowIfNull(store);
        var output = new StringBuilder();
        (string Name, string Caption)? header = null;
        var marks = new List<ScreenMark>();
        foreach (string line in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            string trimmed = line.Trim();
            if (header is null)
            {
                if (trimmed.StartsWith("::: screen", StringComparison.Ordinal))
                {
                    header = ScreenFigure.ParseHeader(trimmed, source);
                    marks.Clear();
                }
                else if (trimmed.StartsWith(":::", StringComparison.Ordinal))
                {
                    throw new ManualException($"{source}：知らない指定、または対応する始まりのない「:::」です：{trimmed}");
                }
                else
                {
                    output.Append(line).Append('\n');
                }

                continue;
            }

            if (trimmed == ":::")
            {
                // 前後を空行にして、Markdown の中で 1 つの HTML のかたまりとして扱わせる
                output.Append('\n').Append(ScreenFigure.Render(store.Load(header.Value.Name), header.Value.Caption, marks, warnings)).Append("\n\n");
                header = null;
            }
            else if (trimmed.Length > 0)
            {
                marks.Add(ScreenFigure.ParseMark(trimmed, source));
            }
        }

        if (header is not null)
        {
            throw new ManualException($"{source}：::: screen {header.Value.Name} が閉じられていません。");
        }

        return output.ToString();
    }

    /// <summary>h1・h2 に id を付け、目次を作る。</summary>
    public static (string Html, IReadOnlyList<TocEntry> Toc) AddHeadingIds(string html)
    {
        var toc = new List<TocEntry>();
        string result = HeadingPattern().Replace(html, m =>
        {
            int level = m.Groups[1].Value[0] - '0';
            string id = $"sec-{toc.Count + 1}";
            toc.Add(new TocEntry(level, id, m.Groups[2].Value));
            return $"<h{level} id=\"{id}\">{m.Groups[2].Value}</h{level}>";
        });
        return (result, toc);
    }

    private static string Page(ManualOptions options, DateOnly today, string? icon, IReadOnlyList<TocEntry> toc, string body)
    {
        string os = PlatformText.DisplayName(options.Platform);
        var html = new StringBuilder();
        html.Append("<!DOCTYPE html>\n<html lang=\"ja\"><head><meta charset=\"utf-8\" />");
        html.Append("<title>").Append(WebUtility.HtmlEncode($"{Title}（{os} 版）")).Append("</title>");
        html.Append("<style>").Append(Css()).Append("</style></head>\n<body class=\"").Append(PlatformText.Name(options.Platform)).Append("\">\n");

        // 表紙
        html.Append("<section class=\"cover\">");
        if (icon is not null)
        {
            html.Append("<div class=\"cover-icon\">").Append(icon).Append("</div>");
        }

        html.Append("<p class=\"cover-title\">Music Software P1</p>");
        html.Append("<p class=\"cover-sub\">説明書（").Append(os).Append(" 版）</p>");
        html.Append("<p class=\"cover-meta\">版 ").Append(WebUtility.HtmlEncode(options.Version)).Append("<br />作成日 ")
            .Append(today.ToString("yyyy年M月d日", CultureInfo.InvariantCulture)).Append("</p>");
        html.Append("<p class=\"cover-note\">はじめて使う方向けの説明書です。アプリの「ヘルプ → 説明書（PDF）」からもいつでも開けます。</p>");
        html.Append("</section>\n");

        // 目次
        html.Append("<nav class=\"toc\"><h1 class=\"toc-title\">目次</h1><ol>");
        foreach (TocEntry entry in toc)
        {
            html.Append(CultureInfo.InvariantCulture, $"<li class=\"toc-{entry.Level}\"><a href=\"#{entry.Id}\">{entry.Html}</a></li>");
        }

        html.Append("</ol></nav>\n<main>\n").Append(body).Append("</main>\n</body></html>\n");
        return html.ToString();
    }

    /// <summary>見た目（埋め込みの manual.css）。</summary>
    internal static string Css()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("manual.css")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [GeneratedRegex(@"<h([12])>(.*?)</h\1>", RegexOptions.Singleline)]
    private static partial Regex HeadingPattern();
}
