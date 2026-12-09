namespace MusicSoftware.Platform.Mac.Files;

/// <summary>
/// macOS 付属の音声変換コマンド afconvert で、MP3・M4A などを WAV に変える。
/// 追加のソフトを同梱しなくても Mac が読める形式（MP3・AAC/M4A・FLAC・CAF など）を扱える。
/// </summary>
public sealed class Afconvert
{
    /// <summary>afconvert の場所</summary>
    public const string CommandPath = "/usr/bin/afconvert";

    private readonly ICommandRunner _runner;

    /// <summary>作成する。</summary>
    public Afconvert(ICommandRunner runner)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
    }

    /// <summary>WAV の中身の形式</summary>
    public enum WavSampleFormat
    {
        /// <summary>32bit 浮動小数点（読み込み用。音質を落とさない）</summary>
        Float32,

        /// <summary>16bit 整数（スマホからの取り込み用。どのソフトでも開ける）</summary>
        Int16,
    }

    /// <summary>afconvert に渡す引数を作る。</summary>
    /// <param name="source">元のファイル</param>
    /// <param name="destination">作る WAV</param>
    /// <param name="format">WAV の中身の形式</param>
    public static IReadOnlyList<string> BuildArguments(string source, string destination, WavSampleFormat format) =>
        new[] { "-f", "WAVE", "-d", format == WavSampleFormat.Float32 ? "LEF32" : "LEI16", source, destination };

    /// <summary>WAV に変える。失敗したら例外。</summary>
    /// <param name="source">元のファイル</param>
    /// <param name="destination">作る WAV</param>
    /// <param name="format">WAV の中身の形式</param>
    /// <exception cref="FileNotFoundException">元のファイルがない</exception>
    /// <exception cref="InvalidDataException">変換できなかった（Mac が読めない形式など）</exception>
    public void ConvertToWav(string source, string destination, WavSampleFormat format)
    {
        if (!File.Exists(source))
        {
            throw new FileNotFoundException("ファイルが見つかりません。", source);
        }

        CommandResult result = _runner.Run(CommandPath, BuildArguments(source, destination, format));
        if (result.ExitCode != 0)
        {
            // 途中までできたファイルは残さない
            File.Delete(destination);
            throw new InvalidDataException($"音声ファイルを読めませんでした（{Path.GetFileName(source)}）。{result.Error.Trim()}");
        }
    }
}
