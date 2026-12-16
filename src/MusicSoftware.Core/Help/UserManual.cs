namespace MusicSoftware.Core.Help;

/// <summary>説明書を開いた結果。</summary>
public enum UserManualOpenResult
{
    /// <summary>PDF を開いた</summary>
    Opened,

    /// <summary>アプリの中に PDF がない（手元でビルドしたアプリなど）</summary>
    NotFound,

    /// <summary>PDF はあるが開けなかった（PDF を読むアプリがないなど）</summary>
    Failed,
}

/// <summary>
/// アプリに同梱した説明書（PDF）を開く（「ヘルプ → 説明書（PDF）」、docs/02_詳細設計書.md 2.23）。
/// 説明書はリリースのときに tools/ManualBuilder が作り、アプリのフォルダの Manual/UserManual.pdf に入れる。
/// Windows 版と Mac 版で中身（写真・手順）が違い、それぞれのアプリにその OS 用の説明書が入る。
/// 開くのは OS の既定の PDF のアプリ（Windows は Edge など、Mac はプレビュー）。
/// </summary>
public static class UserManual
{
    /// <summary>アプリのフォルダの中の置き場所</summary>
    public const string FolderName = "Manual";

    /// <summary>PDF のファイル名</summary>
    public const string FileName = "UserManual.pdf";

    /// <summary>最新の説明書を取れる場所（リリースの資産に添付している）</summary>
    public const string ReleasesUrl = "https://github.com/amasato1221/Music-Software-P1/releases/latest";

    /// <summary>窓の題名</summary>
    public const string Title = "説明書";

    /// <summary>PDF がないときの案内</summary>
    public const string NotFoundMessage =
        "説明書（PDF）が見つかりませんでした。\n最新の説明書は、リリースのページの「Assets」からダウンロードできます。\n" + ReleasesUrl;

    /// <summary>アプリのフォルダの中の PDF の場所。</summary>
    public static string PathIn(string appDirectory)
    {
        ArgumentNullException.ThrowIfNull(appDirectory);
        return Path.Combine(appDirectory, FolderName, FileName);
    }

    /// <summary>開けなかったときの案内。</summary>
    public static string FailedMessage(string path) =>
        $"説明書（PDF）を開けませんでした。PDF を読めるアプリがあるか確かめてください。\n場所：{path}";

    /// <summary>
    /// 説明書を開く。PDF がなければ <see cref="UserManualOpenResult.NotFound"/>、開く処理が例外を出したら <see cref="UserManualOpenResult.Failed"/>。
    /// どちらの場合も <paramref name="showMessage"/> で案内を出す。
    /// </summary>
    /// <param name="appDirectory">アプリのフォルダ（AppContext.BaseDirectory）</param>
    /// <param name="exists">ファイルがあるか</param>
    /// <param name="open">PDF を既定のアプリで開く</param>
    /// <param name="showMessage">案内を出す（題名, 本文）</param>
    public static UserManualOpenResult Open(string appDirectory, Func<string, bool> exists, Action<string> open, Action<string, string> showMessage)
    {
        ArgumentNullException.ThrowIfNull(exists);
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(showMessage);
        string path = PathIn(appDirectory);
        if (!exists(path))
        {
            showMessage(Title, NotFoundMessage);
            return UserManualOpenResult.NotFound;
        }

        try
        {
            open(path);
            return UserManualOpenResult.Opened;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or PlatformNotSupportedException)
        {
            showMessage(Title, FailedMessage(path));
            return UserManualOpenResult.Failed;
        }
    }
}
