using MusicSoftware.Core.Services;

namespace MusicSoftware.Core.Assets;

/// <summary>
/// 画面へドラッグ＆ドロップされた音声ファイルの受け渡し（シーケンサー・サンプラー・オーディオ編集の画面で共通）。
/// アプリの中の一覧（録音一覧・素材ブラウザ・プレイリスト）からのドラッグも、エクスプローラー・Finder からのドラッグも同じに扱う。
/// </summary>
public static class AudioFileDrop
{
    /// <summary>アプリの中の一覧からドラッグするときのデータの名前（ファイルの場所の配列を入れる）</summary>
    public const string DataFormatName = "MusicSoftware.AudioFiles";

    /// <summary>音声ファイルが1つもないときのメッセージ</summary>
    public const string NoAudioMessage = "音声ファイルではないため受け取れません（WAV・MP3 などを落としてください）";

    /// <summary>受け取る拡張子（プレイヤー・素材ブラウザと同じ形式）</summary>
    public static IReadOnlyList<string> Extensions { get; } = new[] { ".wav", ".mp3", ".flac", ".aac", ".m4a", ".wma", ".aif", ".aiff" };

    /// <summary>受け取る音声ファイルか（拡張子で判定、大文字・小文字は区別しない）。</summary>
    public static bool IsAudioFile(string? path) =>
        !string.IsNullOrWhiteSpace(path) && Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>落とされたものから音声ファイルだけを、落とした順に重なりなく取り出す。</summary>
    public static IReadOnlyList<string> SelectAudioFiles(IEnumerable<string?>? paths)
    {
        if (paths is null)
        {
            return Array.Empty<string>();
        }

        return paths.Where(IsAudioFile).Select(p => p!).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>
    /// 落とされた音声ファイルを受け取り先へ渡す。音声ファイルがなければメッセージを出して false。
    /// </summary>
    public static bool Deliver(IAudioImportTarget target, IEnumerable<string?>? paths, IStatusReporter status)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(status);
        IReadOnlyList<string> files = SelectAudioFiles(paths);
        if (files.Count == 0)
        {
            status.Report(NoAudioMessage);
            return false;
        }

        target.ImportAudioFiles(files);
        return true;
    }
}
