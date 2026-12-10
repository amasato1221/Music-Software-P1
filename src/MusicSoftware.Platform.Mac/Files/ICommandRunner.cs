using System.Diagnostics;

namespace MusicSoftware.Platform.Mac.Files;

/// <summary>コマンドの実行結果。</summary>
/// <param name="ExitCode">終了コード（0 が成功）</param>
/// <param name="Error">エラー出力</param>
public sealed record CommandResult(int ExitCode, string Error);

/// <summary>macOS 付属のコマンド（afconvert・open）を実行する（テストで差し替えられるようにする）。</summary>
public interface ICommandRunner
{
    /// <summary>実行して終わるまで待つ。</summary>
    /// <param name="fileName">コマンド</param>
    /// <param name="arguments">引数（1つずつ渡すので空白を含んでもよい）</param>
    CommandResult Run(string fileName, IReadOnlyList<string> arguments);
}

/// <summary>本物のプロセスとして実行する。</summary>
public sealed class ProcessCommandRunner : ICommandRunner
{
    /// <summary>共通のインスタンス</summary>
    public static ProcessCommandRunner Instance { get; } = new();

    private ProcessCommandRunner()
    {
    }

    /// <inheritdoc />
    public CommandResult Run(string fileName, IReadOnlyList<string> arguments)
    {
        var info = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
        };
        foreach (string argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(info) ?? throw new InvalidOperationException($"{fileName} を起動できませんでした。");
        // 出力を読まないと出力が多いときに止まるため、両方読み切る
        Task<string> error = process.StandardError.ReadToEndAsync();
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return new CommandResult(process.ExitCode, error.Result);
    }
}
