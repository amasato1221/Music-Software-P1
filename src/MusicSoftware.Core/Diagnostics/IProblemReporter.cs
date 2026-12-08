namespace MusicSoftware.Core.Diagnostics;

/// <summary>
/// 例外ではない「失敗」（外部ツールの失敗など）を作成者へ送る窓口。
/// 送るかどうか（利用者の同意・送信数の上限）と、個人情報を伏せる処理は実装側で行う。
/// 実装は例外を投げないこと（送れなくても呼び出し元の処理を止めない）。
/// </summary>
public interface IProblemReporter
{
    /// <summary>失敗を送る。</summary>
    void Report(ProblemReport report);
}

/// <summary>送る失敗の内容。</summary>
/// <param name="Category">種類（Sentry のタグ "category" になる。例 "youtube-import"）</param>
/// <param name="Summary">要約（同じ要約の失敗は1つの報告にまとまる）</param>
/// <param name="Details">追加の情報（項目名と値）</param>
public sealed record ProblemReport(string Category, string Summary, IReadOnlyDictionary<string, string?> Details);

/// <summary>何も送らない窓口（送信の仕組みがないとき・テスト用）。</summary>
public sealed class NullProblemReporter : IProblemReporter
{
    /// <summary>共有の1つ</summary>
    public static NullProblemReporter Instance { get; } = new();

    private NullProblemReporter()
    {
    }

    /// <inheritdoc />
    public void Report(ProblemReport report)
    {
    }
}
