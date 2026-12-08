namespace MusicSoftware.Player.Download;

/// <summary>
/// YouTube 取り込みが使う部品。画面側（Views）が本物を、テストが偽物を渡す。
/// </summary>
public sealed class YouTubeImportDependencies
{
    /// <summary>外部プログラムの実行</summary>
    public required IProcessRunner Runner { get; init; }

    /// <summary>ツールの場所</summary>
    public required YouTubeToolPaths Tools { get; init; }

    /// <summary>保存先の既定（ミュージック\MusicSoftwareP1\ダウンロード）</summary>
    public required string DefaultSaveFolder { get; init; }

    /// <summary>ファイルがあるか</summary>
    public Func<string, bool> FileExists { get; init; } = File.Exists;

    /// <summary>ファイルを写す（写し先のフォルダも作り、上書きする）</summary>
    public Action<string, string> CopyFile { get; init; } = (source, destination) =>
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(source, destination, overwrite: true);
    };

    /// <summary>フォルダを作る</summary>
    public Action<string> CreateDirectory { get; init; } = path => Directory.CreateDirectory(path);

    /// <summary>フォルダの中のファイル（その階層だけ）</summary>
    public Func<string, IEnumerable<string>> EnumerateFiles { get; init; } = Directory.EnumerateFiles;

    /// <summary>ファイルを消す</summary>
    public Action<string> DeleteFile { get; init; } = File.Delete;

    /// <summary>エクスプローラーで開く（ファイルならそれを選んだ状態にする）</summary>
    public Action<string> OpenInExplorer { get; init; } = _ => { };

    /// <summary>時刻（自動更新の間隔に使う）</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;
}
