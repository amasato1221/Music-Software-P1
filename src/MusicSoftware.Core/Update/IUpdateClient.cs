namespace MusicSoftware.Core.Update;

/// <summary>
/// 自動更新の仕組み（Velopack）を抽象化したもの。テストでは偽物に差し替える。
/// </summary>
public interface IUpdateClient
{
    /// <summary>Velopack でインストールされたアプリかどうか（開発中の実行では false）</summary>
    bool IsInstalled { get; }

    /// <summary>現在のバージョン（不明なら null）</summary>
    string? CurrentVersion { get; }

    /// <summary>新しいバージョンを確認する。最新なら null。</summary>
    Task<UpdateCheckResult?> CheckForUpdateAsync(CancellationToken cancellationToken);

    /// <summary>確認済みの新しいバージョンをダウンロードする。</summary>
    /// <param name="progress">進み具合（0～100）を受け取る処理</param>
    /// <param name="cancellationToken">中断用</param>
    Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken);

    /// <summary>
    /// ダウンロード済みの更新を適用してアプリを再起動する。アプリの終了処理（設定・プレイリストの保存）を通らずにすぐ終わるため、
    /// アプリからは使わない（「再起動して更新」は <see cref="ApplyOnExit"/> の restart=true を使う）。
    /// </summary>
    void ApplyAndRestart();

    /// <summary>アプリ終了後に、ダウンロード済みの更新を静かに適用する。</summary>
    /// <param name="restart">適用したあとアプリを起動し直すなら true（「再起動して更新」）、終了したままなら false</param>
    void ApplyOnExit(bool restart);
}

/// <summary>新しいバージョンの情報。</summary>
/// <param name="Version">バージョン番号</param>
/// <param name="ReleaseNotesMarkdown">リリースノート（Markdown、ない場合は null）</param>
public sealed record UpdateCheckResult(string Version, string? ReleaseNotesMarkdown);
