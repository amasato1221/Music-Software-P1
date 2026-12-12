namespace MusicSoftware.Core.FileOpen;

/// <summary>レジストリに書く値1つ（HKEY_CURRENT_USER\Software\Classes から下）。</summary>
/// <param name="SubKey">キー（Software\Classes から下の場所）</param>
/// <param name="Name">値の名前（空文字は既定の値）</param>
/// <param name="Value">値</param>
public sealed record RegistryEntry(string SubKey, string Name, string Value);

/// <summary>
/// Windows で .msproj をこのアプリに関連付けるための、レジストリに書く内容（管理者権限のいらない「現在のユーザー」の登録）。
/// 書き込み・削除は Windows 版のアプリ（FileAssociationRegistrar）が行う。
/// </summary>
public static class FileAssociationPlan
{
    /// <summary>Software\Classes の場所（HKEY_CURRENT_USER から下）</summary>
    public const string ClassesRoot = @"Software\Classes";

    /// <summary>曲ファイルの種類の名前（ProgID）</summary>
    public const string ProjectProgId = "MusicSoftwareP1.Project";

    /// <summary>エクスプローラーに出す種類の説明</summary>
    public const string ProjectDescription = "Music Software P1 の曲";

    /// <summary>書く値の一覧を作る。</summary>
    /// <param name="launcherPath">ダブルクリックで起動する実行ファイルの場所</param>
    public static IReadOnlyList<RegistryEntry> Create(string launcherPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(launcherPath);
        if (launcherPath.Contains('"'))
        {
            throw new ArgumentException("実行ファイルの場所に \" は使えません", nameof(launcherPath));
        }

        string ext = FileKinds.ProjectExtension;
        return
        [
            new RegistryEntry(ext, string.Empty, ProjectProgId),
            new RegistryEntry(ext + @"\OpenWithProgids", ProjectProgId, string.Empty),
            new RegistryEntry(ProjectProgId, string.Empty, ProjectDescription),
            new RegistryEntry(ProjectProgId + @"\DefaultIcon", string.Empty, $"\"{launcherPath}\",0"),
            new RegistryEntry(ProjectProgId + @"\shell\open\command", string.Empty, $"\"{launcherPath}\" \"%1\""),
        ];
    }

    /// <summary>
    /// 外すとき、拡張子のキー（.msproj）ごと消してよいか。既定の値がこのアプリの種類のときだけ消す
    /// （ほかのアプリが関連付けを取ったあとなら、このアプリの「プログラムから開く」の候補だけを外す）。
    /// </summary>
    public static bool ShouldDeleteExtensionKey(string? currentDefault) =>
        string.Equals(currentDefault, ProjectProgId, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// ダブルクリックで起動する実行ファイルを決める。インストール先の1つ上のフォルダに Velopack の起動用の実行ファイル
    /// （更新しても場所が変わらない）があればそれ、なければ今の実行ファイル。
    /// </summary>
    /// <param name="appFolder">今のアプリのフォルダ（AppContext.BaseDirectory）</param>
    /// <param name="exeName">実行ファイルの名前（MusicSoftware.exe）</param>
    /// <param name="currentExe">今の実行ファイルの場所</param>
    /// <param name="fileExists">ファイルがあるか</param>
    public static string ResolveLauncher(string appFolder, string exeName, string currentExe, Func<string, bool> fileExists)
    {
        ArgumentNullException.ThrowIfNull(appFolder);
        ArgumentException.ThrowIfNullOrEmpty(exeName);
        ArgumentException.ThrowIfNullOrEmpty(currentExe);
        ArgumentNullException.ThrowIfNull(fileExists);
        string? parent = Path.GetDirectoryName(appFolder.TrimEnd('\\', '/'));
        if (!string.IsNullOrEmpty(parent))
        {
            string stub = Path.Combine(parent, exeName);
            if (fileExists(stub))
            {
                return stub;
            }
        }

        return currentExe;
    }
}
