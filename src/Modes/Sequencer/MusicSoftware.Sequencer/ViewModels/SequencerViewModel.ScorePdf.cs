using MusicSoftware.Sequencer.Export;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>シーケンサーの画面の状態のうち、楽譜の PDF の書き出し（Windows 版の「PDF に書き出す」ボタン、Issue #192）。</summary>
public sealed partial class SequencerViewModel
{
    /// <summary>
    /// 保存先を選んで、楽譜を PDF に書き出す。書き出す中身は画面側が作る（<paramref name="write"/> はページ数を返す）。
    /// 表示できる譜面がなければ知らせて false。書き出したら true（ページ数はステータスバーに出す）。
    /// </summary>
    /// <param name="write">PDF を書き込む処理（書いたページ数を返す）</param>
    public bool ExportScorePdf(Func<Stream, int> write)
    {
        ArgumentNullException.ThrowIfNull(write);
        const string Title = "楽譜を PDF に書き出す";
        // 譜面を出せないとき（トラックがない・ドラム）は、その理由が Message にある
        if (Score.Message is { } reason)
        {
            _context.Dialogs.ShowError(Title, reason);
            return false;
        }

        string? path = _context.Dialogs.SaveFile(Title, ImagePdfWriter.Filter, DefaultFileName(".pdf"));
        if (path is null)
        {
            return false;
        }

        return TryFile("PDF に書き出せませんでした。", path, () =>
        {
            int pages;
            using (FileStream stream = File.Create(path))
            {
                pages = write(stream);
            }

            _context.Status.Report($"楽譜を PDF に書き出しました：{Path.GetFileName(path)}（{pages} ページ）。");
        });
    }
}
