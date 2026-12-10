using System.Diagnostics;
using MusicSoftware.Core.Platform;

namespace MusicSoftware.Core.Tests;

/// <summary>同梱の Visual C++ ランタイムを先に読み込む処理のテスト。</summary>
public class VcRuntimeLoaderTests
{
    private static readonly string App = Path.Combine(Path.GetTempPath(), "app");

    [Fact]
    public void 依存される順に4つを読み込む()
    {
        Assert.Equal(["vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "msvcp140_1.dll"], VcRuntimeLoader.DllNames);
    }

    [Fact]
    public void Windowsで全部あれば完全なパスで順に読み込む()
    {
        var loaded = new List<string>();

        IReadOnlyList<VcRuntimePreloadEntry> results = VcRuntimeLoader.Preload(App, isWindows: true, _ => true, p => { loaded.Add(p); return true; });

        Assert.Equal(VcRuntimeLoader.DllNames.Select(n => Path.Combine(App, n)), loaded);
        Assert.All(results, r => Assert.Equal(VcRuntimePreloadOutcome.Loaded, r.Outcome));
        Assert.Equal(VcRuntimeLoader.DllNames, results.Select(r => r.Name));
    }

    [Fact]
    public void Windows以外では何もしない()
    {
        bool touched = false;

        IReadOnlyList<VcRuntimePreloadEntry> results = VcRuntimeLoader.Preload(App, isWindows: false, _ => { touched = true; return true; }, _ => { touched = true; return true; });

        Assert.Empty(results);
        Assert.False(touched);
    }

    // ファイルあり, 読み込めた → 結果
    [Theory]
    [InlineData(false, true, VcRuntimePreloadOutcome.Missing)]  // 同梱なし（読み込みもしない）
    [InlineData(false, false, VcRuntimePreloadOutcome.Missing)]
    [InlineData(true, true, VcRuntimePreloadOutcome.Loaded)]
    [InlineData(true, false, VcRuntimePreloadOutcome.Failed)]
    public void ファイルの有無と読み込みの結果で分ける(bool exists, bool loads, VcRuntimePreloadOutcome expected)
    {
        int loadCalls = 0;

        IReadOnlyList<VcRuntimePreloadEntry> results = VcRuntimeLoader.Preload(App, isWindows: true, _ => exists, _ => { loadCalls++; return loads; });

        Assert.All(results, r => Assert.Equal(expected, r.Outcome));
        Assert.Equal(exists ? VcRuntimeLoader.DllNames.Count : 0, loadCalls);
    }

    [Fact]
    public void 引数が空なら例外()
    {
        Assert.Throws<ArgumentNullException>(() => VcRuntimeLoader.Preload(null!, true, _ => true, _ => true));
        Assert.Throws<ArgumentNullException>(() => VcRuntimeLoader.Preload(App, true, null!, _ => true));
        Assert.Throws<ArgumentNullException>(() => VcRuntimeLoader.Preload(App, true, _ => true, null!));
        Assert.Throws<ArgumentNullException>(() => VcRuntimeLoader.Describe(null!));
        Assert.Throws<ArgumentNullException>(() => VcRuntimeLoader.LoadedPath(null!, []));
        Assert.Throws<ArgumentNullException>(() => VcRuntimeLoader.LoadedPath("a.dll", null!));
    }

    [Fact]
    public void アプリのフォルダから読み込む処理はこの環境でも落ちない()
    {
        IReadOnlyList<VcRuntimePreloadEntry> results = VcRuntimeLoader.PreloadFromAppFolder();

        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(VcRuntimeLoader.DllNames.Count, results.Count);
        }
        else
        {
            Assert.Empty(results);
        }
    }

    [Fact]
    public void 何もしなかったときは説明なし()
    {
        Assert.Null(VcRuntimeLoader.Describe([]));
    }

    [Fact]
    public void 説明に件数を出す()
    {
        string? text = VcRuntimeLoader.Describe(
        [
            new("vcruntime140.dll", VcRuntimePreloadOutcome.Loaded),
            new("vcruntime140_1.dll", VcRuntimePreloadOutcome.Loaded),
            new("msvcp140.dll", VcRuntimePreloadOutcome.Missing),
            new("msvcp140_1.dll", VcRuntimePreloadOutcome.Loaded),
        ]);

        Assert.Equal("同梱の Visual C++ ランタイムを先に読み込みました（読み込み 3、同梱なし 1、失敗 0）", text);
    }

    [Fact]
    public void 読み込めなかったものは名前も出す()
    {
        string? text = VcRuntimeLoader.Describe(
        [
            new("vcruntime140.dll", VcRuntimePreloadOutcome.Failed),
            new("msvcp140.dll", VcRuntimePreloadOutcome.Failed),
        ]);

        Assert.Equal("同梱の Visual C++ ランタイムを先に読み込みました（読み込み 0、同梱なし 0、失敗 2）。読み込めなかったもの: vcruntime140.dll、msvcp140.dll", text);
    }

    [Fact]
    public void 読み込まれているDLLを名前で探す()
    {
        (string, string)[] modules =
        [
            ("MusicSoftware.exe", @"C:\app\MusicSoftware.exe"),
            ("MSVCP140.dll", @"C:\Program Files\Other\MSVCP140.dll"),
            ("msvcp140.dll", @"C:\app\msvcp140.dll"),
        ];

        Assert.Equal(@"C:\Program Files\Other\MSVCP140.dll", VcRuntimeLoader.LoadedPath("msvcp140.dll", modules)); // 大文字小文字は区別しない・最初のもの
        Assert.Null(VcRuntimeLoader.LoadedPath("vcruntime140.dll", modules));
        Assert.Null(VcRuntimeLoader.LoadedPath("msvcp140.dll", []));
    }

    [Fact]
    public void このアプリに読み込まれているDLLを探せる()
    {
        using Process process = Process.GetCurrentProcess();
        ProcessModule main = process.MainModule!;

        Assert.Equal(main.FileName, VcRuntimeLoader.LoadedPath(main.ModuleName));
        Assert.Null(VcRuntimeLoader.LoadedPath("読み込まれていない名前.dll"));
    }
}
