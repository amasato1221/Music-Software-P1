namespace MusicSoftware.Player.Download;

/// <summary>起動するプログラムと引数</summary>
/// <param name="FileName">プログラムのパス</param>
/// <param name="Arguments">引数（1つずつ。空白を含んでもよい）</param>
public sealed record ProcessRequest(string FileName, IReadOnlyList<string> Arguments);

/// <summary>
/// 外部プログラムを動かす。本物は画面側（Views）の ProcessRunner、テストでは偽物を使う。
/// </summary>
public interface IProcessRunner
{
    /// <summary>
    /// 起動して終わるまで待つ。標準出力と標準エラーは1行ずつ onOutput に渡す（裏のスレッドから呼ばれる）。
    /// 中止されたらプログラムを止めて OperationCanceledException を投げる。
    /// </summary>
    /// <returns>終了コード</returns>
    Task<int> RunAsync(ProcessRequest request, Action<string> onOutput, CancellationToken cancellationToken);
}
