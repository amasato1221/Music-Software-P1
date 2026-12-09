using System.IO;
using System.Diagnostics;
using System.Text;
using MusicSoftware.Player.Download;

namespace MusicSoftware.Player.Avalonia.Devices;

/// <summary>
/// 外部プログラム（yt-dlp）を窓を出さずに動かし、出力を1行ずつ渡す。中止されたら子プロセスごと止める。
/// WPF 版（MusicSoftware.Player.Views）と同じ内容の写し。段階5で WPF 版を消すときに1つにまとめる。
/// </summary>
public sealed class ProcessRunner : IProcessRunner
{
    /// <inheritdoc />
    public async Task<int> RunAsync(ProcessRequest request, Action<string> onOutput, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(onOutput);
        cancellationToken.ThrowIfCancellationRequested();

        var info = new ProcessStartInfo(request.FileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(request.FileName) ?? Environment.CurrentDirectory,
        };
        foreach (string argument in request.Arguments)
        {
            info.ArgumentList.Add(argument);
        }

        // 日本語のタイトルが文字化けしないよう、yt-dlp（Python）の出力を UTF-8 にする
        info.Environment["PYTHONIOENCODING"] = "utf-8";
        info.Environment["PYTHONUTF8"] = "1";

        using var process = new Process { StartInfo = info };
        process.OutputDataReceived += (_, e) => Forward(e.Data, onOutput);
        process.ErrorDataReceived += (_, e) => Forward(e.Data, onOutput);
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);   // ffmpeg・Deno も一緒に止める
                process.WaitForExit(5000);
            }
            catch (InvalidOperationException)
            {
                // すでに終わっていた
            }

            throw;
        }

        process.WaitForExit();   // 出力を最後まで読み切る
        return process.ExitCode;
    }

    private static void Forward(string? line, Action<string> onOutput)
    {
        if (line is not null)
        {
            onOutput(line);
        }
    }
}
