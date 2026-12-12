using System.Diagnostics.CodeAnalysis;

namespace MusicSoftware.ManualBuilder;

/// <summary>コマンドラインの処理（引数を読む → HTML を作る → PDF に印刷する）。</summary>
public static class ManualCli
{
    /// <summary>実行する。成功なら 0、失敗なら 1（理由は <paramref name="error"/> に書く）。</summary>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error, IProcessRunner runner, HostOs os, Func<string, string?> env, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        try
        {
            ManualOptions options = ManualOptions.Parse(args);
            ManualResult result = ManualDocument.Build(options, today);
            foreach (string warning in result.Warnings)
            {
                error.WriteLine($"警告：{warning}");
            }

            string html = options.HtmlPath ?? Path.Combine(Path.GetTempPath(), $"manual-{Guid.NewGuid():N}.html");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(html))!);
            File.WriteAllText(html, result.Html);
            output.WriteLine($"HTML を作りました：{html}");
            if (options.PdfPath is not null)
            {
                try
                {
                    string chrome = ChromePdfPrinter.Find(options.ChromePath, os, File.Exists, env);
                    new ChromePdfPrinter(runner).Print(chrome, html, options.PdfPath, os);
                    output.WriteLine($"PDF を作りました：{options.PdfPath}");
                }
                finally
                {
                    if (options.HtmlPath is null)
                    {
                        File.Delete(html);
                    }
                }
            }

            return 0;
        }
        catch (ManualException ex)
        {
            error.WriteLine($"エラー：{ex.Message}");
            return 1;
        }
    }
}

/// <summary>入口。</summary>
[ExcludeFromCodeCoverage(Justification = "本物の標準出力・プロセス・時計（日本時間）を ManualCli に渡すだけ")]
public static class Program
{
    /// <summary>入口。</summary>
    public static int Main(string[] args) =>
        ManualCli.Run(args, Console.Out, Console.Error, new SystemProcessRunner(), ChromePdfPrinter.CurrentOs(), Environment.GetEnvironmentVariable, DateOnly.FromDateTime(DateTime.UtcNow.AddHours(9)));
}
