using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace MusicSoftware.Core.Platform;

/// <summary>先に読み込んだ結果の種類。</summary>
public enum VcRuntimePreloadOutcome
{
    /// <summary>読み込んだ</summary>
    Loaded,

    /// <summary>アプリのフォルダに無い（開発中のビルドなど。PC に入っている版が使われる）</summary>
    Missing,

    /// <summary>ファイルはあるが読み込めなかった</summary>
    Failed,
}

/// <summary>DLL 1つを先に読み込んだ結果。</summary>
/// <param name="Name">DLL の名前</param>
/// <param name="Outcome">結果</param>
public sealed record VcRuntimePreloadEntry(string Name, VcRuntimePreloadOutcome Outcome);

/// <summary>
/// アプリに同梱した Microsoft Visual C++ ランタイム（msvcp140.dll など）を、起動直後に完全なパスで先に読み込む（Windows のみ）。
/// <para>
/// Windows は「同じ名前の DLL がすでに読み込まれていれば、それを使い回す」。ファイルを開く画面などから
/// ほかのソフト（例: I-O DATA LAN DISK CONNECT）の古いランタイムが先に読み込まれると、後から使う
/// AI の実行部品（ONNX Runtime）がその古い版を使い、例外にならずアプリごと落ちる（v0.11.0-beta.2 で発生）。
/// 起動直後に新しい版を読み込んでおけば、以後はそちらが使い回される（新しい版は古い版を使うソフトとも互換がある）。
/// </para>
/// </summary>
public static class VcRuntimeLoader
{
    /// <summary>先に読み込む DLL（依存される順。msvcp140 は vcruntime140 を使う）</summary>
    public static IReadOnlyList<string> DllNames { get; } =
        ["vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "msvcp140_1.dll"];

    /// <summary>
    /// アプリのフォルダにあるランタイムを順に読み込む。Windows 以外では何もせず空を返す。
    /// </summary>
    /// <param name="appFolder">アプリのフォルダ</param>
    /// <param name="isWindows">Windows か</param>
    /// <param name="fileExists">ファイルがあるか</param>
    /// <param name="tryLoad">完全なパスで読み込む（読み込めたら true）</param>
    public static IReadOnlyList<VcRuntimePreloadEntry> Preload(
        string appFolder, bool isWindows, Func<string, bool> fileExists, Func<string, bool> tryLoad)
    {
        ArgumentNullException.ThrowIfNull(appFolder);
        ArgumentNullException.ThrowIfNull(fileExists);
        ArgumentNullException.ThrowIfNull(tryLoad);
        if (!isWindows)
        {
            return [];
        }

        var results = new List<VcRuntimePreloadEntry>(DllNames.Count);
        foreach (string name in DllNames)
        {
            string path = Path.Combine(appFolder, name);
            VcRuntimePreloadOutcome outcome = !fileExists(path)
                ? VcRuntimePreloadOutcome.Missing
                : tryLoad(path) ? VcRuntimePreloadOutcome.Loaded : VcRuntimePreloadOutcome.Failed;
            results.Add(new VcRuntimePreloadEntry(name, outcome));
        }

        return results;
    }

    /// <summary>このアプリのフォルダのランタイムを先に読み込む（アプリの起動直後、ファイルを開く画面などを出す前に 1 回呼ぶ）。</summary>
    public static IReadOnlyList<VcRuntimePreloadEntry> PreloadFromAppFolder() =>
        Preload(AppContext.BaseDirectory, OperatingSystem.IsWindows(), File.Exists, TryLoadNative);

    /// <summary>ログに残す説明（Windows 以外で何もしなかったときは null）。</summary>
    public static string? Describe(IReadOnlyList<VcRuntimePreloadEntry> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        if (results.Count == 0)
        {
            return null;
        }

        int loaded = results.Count(r => r.Outcome == VcRuntimePreloadOutcome.Loaded);
        int missing = results.Count(r => r.Outcome == VcRuntimePreloadOutcome.Missing);
        var failed = results.Where(r => r.Outcome == VcRuntimePreloadOutcome.Failed).Select(r => r.Name).ToList();
        string text = $"同梱の Visual C++ ランタイムを先に読み込みました（読み込み {loaded}、同梱なし {missing}、失敗 {failed.Count}）";
        return failed.Count > 0 ? $"{text}。読み込めなかったもの: {string.Join("、", failed)}" : text;
    }

    /// <summary>
    /// 今このアプリに読み込まれている DLL のうち、名前（大文字小文字は区別しない）が一致するもののパス。無ければ null。
    /// </summary>
    /// <param name="moduleName">DLL の名前（例: msvcp140.dll）</param>
    /// <param name="modules">読み込まれている DLL（名前とパス）</param>
    public static string? LoadedPath(string moduleName, IEnumerable<(string Name, string Path)> modules)
    {
        ArgumentNullException.ThrowIfNull(moduleName);
        ArgumentNullException.ThrowIfNull(modules);
        foreach ((string name, string path) in modules)
        {
            if (string.Equals(name, moduleName, StringComparison.OrdinalIgnoreCase))
            {
                return path;
            }
        }

        return null;
    }

    /// <summary>今このアプリに読み込まれている DLL のうち、名前が一致するもののパス（無ければ null）。</summary>
    public static string? LoadedPath(string moduleName) => LoadedPath(moduleName, CurrentModules());

    private static IEnumerable<(string Name, string Path)> CurrentModules()
    {
        using Process process = Process.GetCurrentProcess();
        return process.Modules.Cast<ProcessModule>()
            .Select(m => (m.ModuleName, m.FileName))
            .ToList();
    }

    [ExcludeFromCodeCoverage(Justification = "本物の DLL を読み込む（Windows のみ。判定は Preload のテストで確かめる）")]
    private static bool TryLoadNative(string path) => NativeLibrary.TryLoad(path, out _);
}
