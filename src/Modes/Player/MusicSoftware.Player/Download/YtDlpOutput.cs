using System.Globalization;

namespace MusicSoftware.Player.Download;

/// <summary>yt-dlp の出力1行を読んだ結果</summary>
public abstract record YtDlpLine;

/// <summary>ダウンロードの進み具合</summary>
/// <param name="Fraction">0～1。全体の大きさが分からないときは null</param>
public sealed record YtDlpProgressLine(double? Fraction) : YtDlpLine;

/// <summary>変換・結合中</summary>
/// <param name="PostProcessor">処理の名前（yt-dlp の内部名）</param>
public sealed record YtDlpPostProcessLine(string PostProcessor) : YtDlpLine;

/// <summary>保存したファイル</summary>
/// <param name="Path">ファイルのパス</param>
public sealed record YtDlpFileLine(string Path) : YtDlpLine;

/// <summary>エラー</summary>
/// <param name="Message">「ERROR:」の後ろの文</param>
public sealed record YtDlpErrorLine(string Message) : YtDlpLine;

/// <summary>そのほかの行</summary>
/// <param name="Text">行の文字</param>
public sealed record YtDlpOtherLine(string Text) : YtDlpLine;

/// <summary>yt-dlp の出力を読む（印は YtDlpCommand が付けたもの）。</summary>
public static class YtDlpOutput
{
    private const string ErrorPrefix = "ERROR:";

    /// <summary>1行を読む。</summary>
    public static YtDlpLine Parse(string? line)
    {
        string text = line?.Trim() ?? string.Empty;
        if (TryAfterMark(text, YtDlpCommand.ProgressMark, out string rest))
        {
            return new YtDlpProgressLine(ParseFraction(rest));
        }

        if (TryAfterMark(text, YtDlpCommand.PostProcessMark, out rest))
        {
            return new YtDlpPostProcessLine(rest);
        }

        if (TryAfterMark(text, YtDlpCommand.FileMark, out rest) && rest.Length > 0)
        {
            return new YtDlpFileLine(rest);
        }

        if (text.StartsWith(ErrorPrefix, StringComparison.Ordinal))
        {
            return new YtDlpErrorLine(text[ErrorPrefix.Length..].Trim());
        }

        return new YtDlpOtherLine(text);
    }

    /// <summary>「受信済み 全体 全体の見込み」から割合を出す。値がないところは "NA" になる。</summary>
    internal static double? ParseFraction(string values)
    {
        string[] parts = values.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        double? done = parts.Length > 0 ? Number(parts[0]) : null;
        double? total = parts.Length > 1 ? Number(parts[1]) : null;
        double? estimate = parts.Length > 2 ? Number(parts[2]) : null;
        double? whole = total > 0 ? total : estimate > 0 ? estimate : null;
        if (done is null || whole is null)
        {
            return null;
        }

        return Math.Clamp(done.Value / whole.Value, 0, 1);
    }

    private static double? Number(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value) ? value : null;

    private static bool TryAfterMark(string text, string mark, out string rest)
    {
        if (text == mark || text.StartsWith(mark + " ", StringComparison.Ordinal))
        {
            rest = text[mark.Length..].Trim();
            return true;
        }

        rest = string.Empty;
        return false;
    }
}
