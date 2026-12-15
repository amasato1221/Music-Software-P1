using System.Reflection;
using System.Text.RegularExpressions;

namespace MusicSoftware.Core.Help;

/// <summary>
/// ライセンス一覧（リポジトリ直下の THIRD-PARTY-NOTICES.md、Issue #177）を読み、画面向けにする。
/// WPF 版・Mac 版の csproj で LogicalName を <see cref="ResourceName"/> にして埋め込み、「ヘルプ → バージョン情報 → ライセンス一覧…」で表示する。
/// 一覧と実際の同梱物の食い違いは、テストで <see cref="CodeSpans"/> と <see cref="IsListedPath"/> を使って調べる。
/// </summary>
public static class ThirdPartyNotices
{
    /// <summary>埋め込んだリソースの名前</summary>
    public const string ResourceName = "THIRD-PARTY-NOTICES.md";

    /// <summary>画面の見出し（一覧を読めなかったときにも使う）</summary>
    public const string Title = "ライセンス一覧";

    /// <summary>一覧を読めなかったときの本文</summary>
    public const string MissingBody =
        "ライセンス一覧を読み込めませんでした。リポジトリの THIRD-PARTY-NOTICES.md（https://github.com/amasato1221/Music-Software-P1）で同じ内容を読めます。";

    private static readonly Regex Comment = new(@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private static readonly Regex Code = new(@"`(?<text>[^`\r\n]+)`", RegexOptions.CultureInvariant);

    /// <summary>埋め込んだ一覧を読む。無い・読めないときは null。</summary>
    public static string? Read(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        try
        {
            using Stream? stream = assembly.GetManifestResourceStream(ResourceName);
            if (stream is null)
            {
                return null;
            }

            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or FileLoadException or BadImageFormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// 画面に出す形にする（書き方の決まりのコメントは外し、見出し・箇条書きは使い方の手引きと同じ置き換え）。
    /// 空・読めない・「# 」の見出しがないときは、読めなかった旨のページにする。
    /// </summary>
    public static UserGuidePage ToPage(string? markdown)
    {
        UserGuidePage? page = markdown is null ? null : UserGuideParser.ParsePage(Comment.Replace(markdown, string.Empty));
        return page is null ? new UserGuidePage(Title, null, MissingBody) : page;
    }

    /// <summary>バッククォートで囲んだ文字（パッケージ名・置き場所）を、出てくる順に重なりなく返す（空白だけのものは除く）。</summary>
    public static IReadOnlyList<string> CodeSpans(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        return Code.Matches(Comment.Replace(markdown, string.Empty))
            .Select(m => m.Groups["text"].Value.Trim())
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// リポジトリでのパス（区切りは / か \）が一覧に載っているか。
    /// 載っている書き方は、同じパス、または「/」で終わるフォルダの中（下の階層を含む）。大文字・小文字は区別する。
    /// </summary>
    public static bool IsListedPath(string relativePath, IEnumerable<string> listed)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        ArgumentNullException.ThrowIfNull(listed);
        string path = relativePath.Replace('\\', '/');
        foreach (string entry in listed)
        {
            string item = entry.Replace('\\', '/');
            bool isFolder = item.EndsWith('/');
            if (item == path || (isFolder && path.StartsWith(item, StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }
}
