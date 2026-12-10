namespace MusicSoftware.Player.Separation;

/// <summary>
/// AI の実行部品（ONNX Runtime）が使う Microsoft Visual C++ ランタイム（msvcp140.dll）の版を確かめる。
/// 古い版のまま ONNX Runtime を読み込むと、例外にならずアプリごと落ちる（v0.7.0 で発生）ため、読み込む前に確かめる。
/// リリース版はアプリのフォルダに新しい版を同梱している（build/Copy-VcRuntime.ps1）。
/// </summary>
public static class VcRuntimeCheck
{
    /// <summary>ランタイムの DLL の名前</summary>
    public const string DllName = "msvcp140.dll";

    /// <summary>入れ直すときの取得先（Microsoft の最新版の配布先）</summary>
    public const string DownloadUrl = "https://aka.ms/vc14/vc_redist.x64.exe";

    /// <summary>必要な版（ONNX Runtime 1.32 を作ったコンパイラーの版 14.44 以上）</summary>
    public static Version MinimumVersion { get; } = new(14, 44);

    /// <summary>
    /// 問題があればその説明を、なければ null を返す。
    /// すでにアプリに読み込まれている DLL があれば、AI もそれを使い回すので、その版を最優先で見る
    /// （ほかのソフトの古い版が先に読み込まれていると落ちるため。v0.11.0-beta.2 で発生）。
    /// 読み込まれていなければ、アプリのフォルダにある DLL が先に読み込まれるので、そちらを優先して見る。
    /// </summary>
    /// <param name="fileVersion">ファイルの版を返す処理（無ければ null）</param>
    /// <param name="appFolder">アプリのフォルダ</param>
    /// <param name="systemFolder">Windows の System32 フォルダ</param>
    /// <param name="loadedPath">すでにアプリに読み込まれている msvcp140.dll のパス（読み込まれていなければ null）</param>
    public static string? FindProblem(Func<string, Version?> fileVersion, string appFolder, string systemFolder, string? loadedPath = null)
    {
        ArgumentNullException.ThrowIfNull(fileVersion);
        Version? loaded = loadedPath is null ? null : fileVersion(loadedPath);
        if (loaded is not null && loaded < MinimumVersion)
        {
            return $"ほかのソフトの古い Microsoft Visual C++ ランタイムがアプリに読み込まれているため、パート分離の AI を動かせません"
                + $"（{loadedPath}、今の版 {loaded}、必要な版 {MinimumVersion} 以上）。\n"
                + "アプリを起動し直してから、もう一度試してください。直らないときは、次の場所から新しい版を入れてください。\n"
                + DownloadUrl;
        }

        if (loaded is not null)
        {
            return null; // 読み込まれている版が新しい（AI はこれを使う）
        }

        Version? used = fileVersion(Path.Combine(appFolder, DllName)) ?? fileVersion(Path.Combine(systemFolder, DllName));
        if (used is null)
        {
            return "パート分離に必要な Microsoft Visual C++ ランタイムが見つかりません。\n"
                + $"次の場所から入れてから、もう一度試してください。\n{DownloadUrl}";
        }

        if (used < MinimumVersion)
        {
            return $"Microsoft Visual C++ ランタイムが古いため、パート分離の AI を動かせません（今の版 {used}、必要な版 {MinimumVersion} 以上）。\n"
                + $"次の場所から新しい版を入れてから、もう一度試してください。\n{DownloadUrl}";
        }

        return null;
    }
}
