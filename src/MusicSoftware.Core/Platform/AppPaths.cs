namespace MusicSoftware.Core.Platform;

/// <summary>
/// データの保存場所（OS ごとに決める）。Windows とそれ以外（Linux）は今までと同じ場所、
/// macOS は Mac の決まり（~/Library/Application Support など）に合わせる。
/// </summary>
public sealed class AppPaths
{
    /// <summary>データを置くフォルダ名</summary>
    public const string DataFolderName = "MusicSoftwareP1";

    private AppPaths(string roamingData, string localData, string logs, string music)
    {
        RoamingData = roamingData;
        LocalData = localData;
        Logs = logs;
        Music = music;
    }

    /// <summary>今動いている OS の保存場所</summary>
    public static AppPaths Current { get; } = Create(OsInfo.Current, Environment.GetFolderPath);

    /// <summary>設定・プリセット・キットなど（Windows は %APPDATA%\MusicSoftwareP1）</summary>
    public string RoamingData { get; }

    /// <summary>AI モデル・更新した yt-dlp など（Windows は %LOCALAPPDATA%\MusicSoftwareP1）</summary>
    public string LocalData { get; }

    /// <summary>ログ（Windows は %LOCALAPPDATA%\MusicSoftwareP1\logs）</summary>
    public string Logs { get; }

    /// <summary>録音・取り込み・パート分離などの音声（Windows は ミュージック\MusicSoftwareP1）</summary>
    public string Music { get; }

    /// <summary>
    /// 保存場所を決める。
    /// </summary>
    /// <param name="os">OS の種類</param>
    /// <param name="getFolder">OS の特別なフォルダの場所を返す関数（通常は Environment.GetFolderPath）</param>
    public static AppPaths Create(OsKind os, Func<Environment.SpecialFolder, string> getFolder)
    {
        ArgumentNullException.ThrowIfNull(getFolder);
        if (os == OsKind.MacOS)
        {
            string home = getFolder(Environment.SpecialFolder.UserProfile);
            string support = Path.Combine(home, "Library", "Application Support", DataFolderName);
            return new AppPaths(
                support,
                Path.Combine(support, "local"),
                Path.Combine(home, "Library", "Logs", DataFolderName),
                Path.Combine(home, "Music", DataFolderName));
        }

        string local = Path.Combine(getFolder(Environment.SpecialFolder.LocalApplicationData), DataFolderName);
        return new AppPaths(
            Path.Combine(getFolder(Environment.SpecialFolder.ApplicationData), DataFolderName),
            local,
            Path.Combine(local, "logs"),
            Path.Combine(getFolder(Environment.SpecialFolder.MyMusic), DataFolderName));
    }
}
