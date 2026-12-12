using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace MusicSoftware.ManualBuilder;

/// <summary>この道具を動かしている OS（Chrome の探し方が変わる）。</summary>
public enum HostOs
{
    /// <summary>Windows</summary>
    Windows,

    /// <summary>macOS</summary>
    MacOS,

    /// <summary>Linux</summary>
    Linux,
}

/// <summary>外のプログラムを動かす（テストでは偽物に替える）。</summary>
public interface IProcessRunner
{
    /// <summary>動かして終わるまで待ち、終了コードを返す。時間内に終わらなければ止めて -1。</summary>
    int Run(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout);
}

/// <summary>
/// HTML を Chrome（なければ Edge・Chromium）のヘッドレスで PDF に印刷する。
/// GitHub Actions の windows-latest・macos の実行機には Chrome が入っている（Windows は Edge も必ずある）。
/// </summary>
public sealed class ChromePdfPrinter
{
    /// <summary>印刷の待ち時間の上限</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(3);

    private readonly IProcessRunner _runner;

    /// <summary>作成する。</summary>
    public ChromePdfPrinter(IProcessRunner runner) => _runner = runner ?? throw new ArgumentNullException(nameof(runner));

    /// <summary>
    /// Chrome の場所を決める。指定があればそれ（なければエラー）、次に環境変数 CHROME_PATH、次に OS ごとの決まった場所。
    /// </summary>
    public static string Find(string? explicitPath, HostOs os, Func<string, bool> exists, Func<string, string?> env)
    {
        ArgumentNullException.ThrowIfNull(exists);
        ArgumentNullException.ThrowIfNull(env);
        if (explicitPath is not null)
        {
            return exists(explicitPath) ? explicitPath : throw new ManualException($"指定の Chrome がありません：{explicitPath}");
        }

        if (env("CHROME_PATH") is { Length: > 0 } fromEnv && exists(fromEnv))
        {
            return fromEnv;
        }

        foreach (string candidate in Candidates(os, env))
        {
            if (exists(candidate))
            {
                return candidate;
            }
        }

        throw new ManualException("PDF にするための Chrome（または Edge・Chromium）が見つかりません。--chrome で場所を指定してください。");
    }

    /// <summary>OS ごとの決まった場所（探す順）。</summary>
    public static IEnumerable<string> Candidates(HostOs os, Func<string, string?> env)
    {
        ArgumentNullException.ThrowIfNull(env);
        switch (os)
        {
            case HostOs.Windows:
                foreach (string root in new[] { env("ProgramFiles"), env("ProgramFiles(x86)"), env("LOCALAPPDATA") }.OfType<string>())
                {
                    yield return Path.Combine(root, "Google", "Chrome", "Application", "chrome.exe");
                }

                foreach (string root in new[] { env("ProgramFiles(x86)"), env("ProgramFiles") }.OfType<string>())
                {
                    yield return Path.Combine(root, "Microsoft", "Edge", "Application", "msedge.exe");
                }

                break;
            case HostOs.MacOS:
                yield return "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome";
                yield return "/Applications/Chromium.app/Contents/MacOS/Chromium";
                yield return "/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge";
                break;
            default:
                yield return "/usr/bin/google-chrome";
                yield return "/usr/bin/chromium";
                yield return "/usr/bin/chromium-browser";
                break;
        }
    }

    /// <summary>Chrome に渡す引数（ヘッダー・フッターなし、背景色も印刷）。Linux はコンテナで動くことが多いので sandbox を切る。</summary>
    public static IReadOnlyList<string> Arguments(string htmlPath, string pdfPath, string profileDir, HostOs os)
    {
        var args = new List<string>
        {
            "--headless=new",
            "--disable-gpu",
            "--no-first-run",
            "--no-default-browser-check",
            $"--user-data-dir={profileDir}",
            "--no-pdf-header-footer",
            "--virtual-time-budget=20000",
            $"--print-to-pdf={pdfPath}",
        };
        if (os == HostOs.Linux)
        {
            args.Insert(0, "--no-sandbox");
        }

        args.Add(new Uri(Path.GetFullPath(htmlPath)).AbsoluteUri);
        return args;
    }

    /// <summary>印刷する。PDF ができなければ <see cref="ManualException"/>。</summary>
    public void Print(string chromePath, string htmlPath, string pdfPath, HostOs os)
    {
        string full = Path.GetFullPath(pdfPath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.Delete(full);
        string profile = Path.Combine(Path.GetTempPath(), "manual-chrome-" + Guid.NewGuid().ToString("N"));
        try
        {
            int code = _runner.Run(chromePath, Arguments(htmlPath, full, profile, os), Timeout);
            if (code != 0 || !File.Exists(full) || new FileInfo(full).Length == 0)
            {
                throw new ManualException($"PDF を作れませんでした（Chrome の終了コード {code}）：{full}");
            }
        }
        finally
        {
            if (Directory.Exists(profile))
            {
                Directory.Delete(profile, true);
            }
        }
    }

    /// <summary>今の OS。</summary>
    [ExcludeFromCodeCoverage(Justification = "動かしている OS を返すだけ")]
    public static HostOs CurrentOs() =>
        OperatingSystem.IsWindows() ? HostOs.Windows : OperatingSystem.IsMacOS() ? HostOs.MacOS : HostOs.Linux;
}

/// <summary>本物のプログラムを動かす。</summary>
[ExcludeFromCodeCoverage(Justification = "Process を動かすだけ。CI で実際に PDF を作って確かめる")]
public sealed class SystemProcessRunner : IProcessRunner
{
    /// <inheritdoc />
    public int Run(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        var info = new ProcessStartInfo(fileName) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (string a in arguments)
        {
            info.ArgumentList.Add(a);
        }

        using Process process = Process.Start(info)!;
        process.OutputDataReceived += (_, _) => { };
        process.ErrorDataReceived += (_, _) => { };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        if (!process.WaitForExit(timeout))
        {
            process.Kill(true);
            return -1;
        }

        return process.ExitCode;
    }
}
