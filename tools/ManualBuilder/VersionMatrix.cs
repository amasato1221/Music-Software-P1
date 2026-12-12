using System.Globalization;
using System.Net;
using System.Text;

namespace MusicSoftware.ManualBuilder;

/// <summary>ある版での機能の状態。</summary>
public enum FeatureState
{
    /// <summary>✕ 使えない（まだ無い、またはなくなった）</summary>
    No,

    /// <summary>△ 一部だけ使える・制限あり</summary>
    Partial,

    /// <summary>◯ 使える</summary>
    Yes,
}

/// <summary>状態が変わった版（版の一覧での位置）と、その版からの状態。</summary>
public sealed record FeatureChange(int VersionIndex, FeatureState State);

/// <summary>一覧表の 1 機能（横軸の 1 列）。</summary>
/// <param name="Name">機能の名前</param>
/// <param name="Windows">Windows 版での変化（版の順）</param>
/// <param name="Mac">Mac 版での変化（版の順）</param>
/// <param name="WindowsNote">Windows 版の補足（無ければ空）</param>
/// <param name="MacNote">Mac 版の補足（無ければ空）</param>
public sealed record MatrixFeature(string Name, IReadOnlyList<FeatureChange> Windows, IReadOnlyList<FeatureChange> Mac, string WindowsNote, string MacNote)
{
    /// <summary>対象の OS での変化。</summary>
    public IReadOnlyList<FeatureChange> ChangesFor(TargetPlatform platform) => platform == TargetPlatform.Mac ? Mac : Windows;

    /// <summary>対象の OS での補足。</summary>
    public string NoteFor(TargetPlatform platform) => platform == TargetPlatform.Mac ? MacNote : WindowsNote;
}

/// <summary>一覧表 1 つ（モードなどのまとまり）。</summary>
public sealed record MatrixSection(string Title, IReadOnlyList<MatrixFeature> Features);

/// <summary>機能と版の一覧ファイルの中身。</summary>
/// <param name="Versions">版（古い順）</param>
/// <param name="MacFirstIndex">Mac 版が最初に出た版の位置</param>
/// <param name="Sections">表</param>
public sealed record MatrixData(IReadOnlyList<string> Versions, int MacFirstIndex, IReadOnlyList<MatrixSection> Sections);

/// <summary>
/// 版ごとの機能の一覧表（縦＝版、横＝機能、◯△✕）を作る。
/// 原稿に <c>::: versions ファイル名</c> の行を書くと、その一覧ファイル（docs/説明書/版ごとの機能.txt）から表を作って置き換える。
/// 一覧ファイルの書き方はファイルの先頭の説明と docs/説明書/README.md を見る。
/// </summary>
public static class VersionMatrix
{
    /// <summary>原稿の指定の書き出し</summary>
    public const string Directive = "::: versions";

    private const string VersionsKey = "版:";
    private const string MacFirstKey = "Mac版の最初の版:";

    private static readonly Dictionary<char, FeatureState> Marks = new()
    {
        ['◯'] = FeatureState.Yes,
        ['△'] = FeatureState.Partial,
        ['✕'] = FeatureState.No,
    };

    private static readonly Dictionary<FeatureState, (string Mark, string Css, string Label)> Looks = new()
    {
        [FeatureState.Yes] = ("◯", "yes", "使える"),
        [FeatureState.Partial] = ("△", "part", "一部だけ・制限あり"),
        [FeatureState.No] = ("✕", "no", "使えない"),
    };

    /// <summary><c>::: versions ファイル名</c> の行を一覧表の HTML に置き換える。ファイル名は原稿のフォルダからの場所。</summary>
    public static string Expand(string markdown, string baseDir, TargetPlatform platform, string version, string source)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var output = new StringBuilder();
        foreach (string line in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            string trimmed = line.Trim();
            if (!trimmed.StartsWith(Directive, StringComparison.Ordinal))
            {
                output.Append(line).Append('\n');
                continue;
            }

            string relative = trimmed[Directive.Length..].Trim();
            string path = Path.GetFullPath(Path.Combine(baseDir, relative));
            if (relative.Length == 0 || !File.Exists(path))
            {
                throw new ManualException($"{source}：機能と版の一覧ファイルがありません：{relative}");
            }

            MatrixData data = Parse(File.ReadAllText(path), relative);

            // 前後を空行にして、Markdown の中で HTML のかたまりとして扱わせる
            output.Append('\n').Append(Render(data, platform, version)).Append("\n\n");
        }

        return output.ToString();
    }

    /// <summary>一覧ファイルを読む。書き方の誤りは <see cref="ManualException"/>（ファイル名と行番号つき）。</summary>
    public static MatrixData Parse(string text, string source)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<string>? versions = null;
        string? macFirst = null;
        var sections = new List<(string Title, List<MatrixFeature> Features)>();
        int lineNo = 0;
        foreach (string raw in text.ReplaceLineEndings("\n").Split('\n'))
        {
            lineNo++;
            string line = raw.Trim();
            string where = $"{source} {lineNo} 行目";
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith(VersionsKey, StringComparison.Ordinal))
            {
                versions = ParseVersions(line[VersionsKey.Length..], where);
            }
            else if (line.StartsWith(MacFirstKey, StringComparison.Ordinal))
            {
                macFirst = line[MacFirstKey.Length..].Trim();
            }
            else if (line.StartsWith('[') && line.EndsWith(']') && line.Length > 2)
            {
                sections.Add((line[1..^1].Trim(), new List<MatrixFeature>()));
            }
            else if (line.Contains('|', StringComparison.Ordinal))
            {
                if (versions is null || sections.Count == 0)
                {
                    throw new ManualException($"{where}：機能の行より前に「版:」の行と「[表の名前]」の行が必要です。");
                }

                sections[^1].Features.Add(ParseFeature(line, versions, where));
            }
            else
            {
                throw new ManualException($"{where}：読めない行です：{line}");
            }
        }

        if (versions is null || sections.Count == 0)
        {
            throw new ManualException($"{source}：「版:」の行と、表（[表の名前] と機能の行）が必要です。");
        }

        int macFirstIndex = macFirst is null ? 0 : versions.IndexOf(macFirst);
        if (macFirstIndex < 0)
        {
            throw new ManualException($"{source}：「Mac版の最初の版」が「版:」の一覧にありません：{macFirst}");
        }

        foreach ((string title, List<MatrixFeature> features) in sections)
        {
            if (features.Count == 0)
            {
                throw new ManualException($"{source}：表「{title}」に機能がありません。");
            }

            MatrixFeature? early = features.FirstOrDefault(f => f.Mac.Count > 0 && f.Mac[0].VersionIndex < macFirstIndex);
            if (early is not null)
            {
                throw new ManualException($"{source}：「{early.Name}」の Mac 版の版が、Mac 版の最初の版（{versions[macFirstIndex]}）より前です。");
            }
        }

        return new MatrixData(versions, macFirstIndex, sections.Select(s => new MatrixSection(s.Title, s.Features)).ToList());
    }

    /// <summary>「版:」の後ろ（空白区切り、古い順、重なりなし、数字の版）を読む。</summary>
    internal static List<string> ParseVersions(string text, string where)
    {
        var versions = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (versions.Count == 0)
        {
            throw new ManualException($"{where}：「版:」に版がありません。");
        }

        Version? previous = null;
        foreach (string v in versions)
        {
            if (!System.Version.TryParse(v, out Version? parsed))
            {
                throw new ManualException($"{where}：版の書き方が違います：{v}");
            }

            if (previous is not null && parsed <= previous)
            {
                throw new ManualException($"{where}：版は古い順に、重ならないように並べます：{v}");
            }

            previous = parsed;
        }

        return versions;
    }

    /// <summary>機能の行（<c>名前 | Windows | Mac | Windows の補足 | Mac の補足</c>、補足は省略可）を読む。</summary>
    internal static MatrixFeature ParseFeature(string line, IReadOnlyList<string> versions, string where)
    {
        string[] cells = line.Split('|').Select(c => c.Trim()).ToArray();
        if (cells.Length is < 3 or > 5 || cells[0].Length == 0)
        {
            throw new ManualException($"{where}：機能の行は「名前 | Windows | Mac | Windows の補足 | Mac の補足」（補足は省略可）です：{line}");
        }

        return new MatrixFeature(
            cells[0],
            ParseChanges(cells[1], versions, where),
            ParseChanges(cells[2], versions, where),
            cells.Length > 3 ? cells[3] : string.Empty,
            cells.Length > 4 ? cells[4] : string.Empty);
    }

    /// <summary>
    /// OS の欄を読む。<c>-</c> は「どの版でも使えない」。ほかは空白区切りの「版」か「版＋記号（◯△✕）」で、
    /// 記号が無ければ ◯。版は一覧にあるものを古い順に書く。
    /// </summary>
    internal static List<FeatureChange> ParseChanges(string cell, IReadOnlyList<string> versions, string where)
    {
        var changes = new List<FeatureChange>();
        if (cell == "-")
        {
            return changes;
        }

        string[] tokens = cell.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            throw new ManualException($"{where}：OS の欄が空です（使えないときは - を書きます）。");
        }

        foreach (string token in tokens)
        {
            FeatureState state = FeatureState.Yes;
            string version = token;
            if (Marks.TryGetValue(token[^1], out FeatureState marked))
            {
                state = marked;
                version = token[..^1];
            }

            int index = IndexOf(versions, version);
            if (index < 0)
            {
                throw new ManualException($"{where}：「版:」の一覧に無い版です：{token}");
            }

            if (changes.Count > 0 && index <= changes[^1].VersionIndex)
            {
                throw new ManualException($"{where}：版は古い順に、重ならないように書きます：{cell}");
            }

            changes.Add(new FeatureChange(index, state));
        }

        return changes;
    }

    private static int IndexOf(IReadOnlyList<string> versions, string version)
    {
        for (int i = 0; i < versions.Count; i++)
        {
            if (versions[i] == version)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>その版（位置）での状態。最初の変化より前は使えない。</summary>
    public static FeatureState StateAt(IReadOnlyList<FeatureChange> changes, int versionIndex)
    {
        ArgumentNullException.ThrowIfNull(changes);
        FeatureState state = FeatureState.No;
        foreach (FeatureChange change in changes)
        {
            if (change.VersionIndex > versionIndex)
            {
                break;
            }

            state = change.State;
        }

        return state;
    }

    /// <summary>
    /// 表に載せる版の位置。説明書の版（例 0.14.0、0.14.0-beta.2）より新しい版は載せない。
    /// 版が数字でない（「開発中」など）か、載せる版が 1 つも無いときは全部。
    /// </summary>
    public static IReadOnlyList<int> VisibleVersions(IReadOnlyList<string> versions, string current)
    {
        ArgumentNullException.ThrowIfNull(versions);
        var all = Enumerable.Range(0, versions.Count).ToList();
        if (!System.Version.TryParse(BaseVersion(current), out Version? limit))
        {
            return all;
        }

        var visible = all.Where(i => System.Version.Parse(versions[i]) <= limit).ToList();
        return visible.Count > 0 ? visible : all;
    }

    /// <summary>版の「-」より前（0.14.0-beta.2 → 0.14.0）。</summary>
    public static string BaseVersion(string version)
    {
        ArgumentNullException.ThrowIfNull(version);
        int dash = version.IndexOf('-', StringComparison.Ordinal);
        return dash < 0 ? version : version[..dash];
    }

    /// <summary>表を HTML にする。表ごとに横向きのページにする。</summary>
    public static string Render(MatrixData data, TargetPlatform platform, string currentVersion)
    {
        ArgumentNullException.ThrowIfNull(data);
        IReadOnlyList<int> rows = VisibleVersions(data.Versions, currentVersion);
        string current = BaseVersion(currentVersion);
        int firstIndex = platform == TargetPlatform.Mac ? data.MacFirstIndex : 0;
        var html = new StringBuilder();
        foreach (MatrixSection section in data.Sections)
        {
            html.Append("<div class=\"matrix-page\">");
            html.Append("<h2>").Append(WebUtility.HtmlEncode(section.Title)).Append("</h2>");
            html.Append(Legend());
            html.Append("<table class=\"matrix\"><thead><tr><th class=\"ver\">版</th>");
            foreach (MatrixFeature feature in section.Features)
            {
                string note = feature.NoteFor(platform).Length > 0 ? "※" : string.Empty;
                html.Append("<th class=\"feat\"><span>").Append(WebUtility.HtmlEncode(feature.Name)).Append(note).Append("</span></th>");
            }

            html.Append("</tr></thead><tbody>");
            foreach (int row in rows)
            {
                AppendRow(html, data, section, platform, row, firstIndex, current);
            }

            html.Append("</tbody></table>");
            AppendNotes(html, section, platform);
            html.Append("</div>");
        }

        return html.ToString();
    }

    private static void AppendRow(StringBuilder html, MatrixData data, MatrixSection section, TargetPlatform platform, int row, int firstIndex, string current)
    {
        string version = data.Versions[row];
        bool isCurrent = version == current;
        html.Append(isCurrent ? "<tr class=\"current\">" : "<tr>");
        html.Append("<th class=\"ver\">").Append(WebUtility.HtmlEncode(version));
        if (isCurrent)
        {
            html.Append("<small>この版</small>");
        }

        html.Append("</th>");
        if (row < firstIndex)
        {
            // Mac 版がまだ無い版
            html.Append(CultureInfo.InvariantCulture, $"<td class=\"none\" colspan=\"{section.Features.Count}\">— Mac 版はまだありません</td></tr>");
            return;
        }

        foreach (MatrixFeature feature in section.Features)
        {
            IReadOnlyList<FeatureChange> changes = feature.ChangesFor(platform);
            FeatureState state = StateAt(changes, row);

            // 前の版（Mac 版が無かった版は「使えない」とみなす）から変わったマスに色を付ける
            FeatureState before = row - 1 >= firstIndex ? StateAt(changes, row - 1) : FeatureState.No;
            (string mark, string css, string label) = Looks[state];
            string changed = state != before ? " changed" : string.Empty;
            html.Append(CultureInfo.InvariantCulture, $"<td class=\"{css}{changed}\" title=\"{label}\">{mark}</td>");
        }

        html.Append("</tr>");
    }

    private static void AppendNotes(StringBuilder html, MatrixSection section, TargetPlatform platform)
    {
        var notes = section.Features.Where(f => f.NoteFor(platform).Length > 0).ToList();
        if (notes.Count == 0)
        {
            return;
        }

        html.Append("<ul class=\"matrix-notes\">");
        foreach (MatrixFeature feature in notes)
        {
            html.Append("<li>※ ").Append(WebUtility.HtmlEncode(feature.Name)).Append("：").Append(WebUtility.HtmlEncode(feature.NoteFor(platform))).Append("</li>");
        }

        html.Append("</ul>");
    }

    private static string Legend() =>
        "<p class=\"matrix-legend\"><span class=\"yes\">◯</span> 使える　<span class=\"part\">△</span> 一部だけ・制限あり　<span class=\"no\">✕</span> 使えない（まだ無い・なくなった）　<span class=\"changed-sample\">色の濃いマス</span> その版で変わったところ</p>";
}
