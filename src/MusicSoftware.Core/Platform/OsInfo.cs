namespace MusicSoftware.Core.Platform;

/// <summary>アプリが動いている OS の種類。</summary>
public enum OsKind
{
    /// <summary>Windows</summary>
    Windows,

    /// <summary>macOS</summary>
    MacOS,

    /// <summary>それ以外（Linux。自動テストで使う）</summary>
    Other,
}

/// <summary>OS の判別。</summary>
public static class OsInfo
{
    /// <summary>今動いている OS</summary>
    public static OsKind Current { get; } = Detect(OperatingSystem.IsWindows(), OperatingSystem.IsMacOS());

    /// <summary>
    /// OS の種類を決める（テストで全分岐を確かめられるよう、判定の材料を引数で受け取る）。
    /// </summary>
    /// <param name="isWindows">Windows か</param>
    /// <param name="isMacOS">macOS か</param>
    public static OsKind Detect(bool isWindows, bool isMacOS)
    {
        if (isWindows)
        {
            return OsKind.Windows;
        }

        return isMacOS ? OsKind.MacOS : OsKind.Other;
    }
}
