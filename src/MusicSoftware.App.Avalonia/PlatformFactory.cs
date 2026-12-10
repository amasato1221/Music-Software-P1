using System.Diagnostics.CodeAnalysis;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;

namespace MusicSoftware.App.Avalonia;

/// <summary>
/// OS ごとの部品を作る。Windows 用ビルド（net10.0-windows）は Windows 用の部品、それ以外（Mac 用ビルド）は Mac 用の部品。
/// </summary>
internal static class PlatformFactory
{
    /// <summary>Mac で MP3・M4A などを読むときの一時的な WAV を置くフォルダ</summary>
    public static string MacTempFolder => Path.Combine(Path.GetTempPath(), "MusicSoftwareP1");

    /// <summary>作成する（デバイスはまだ開かない）。</summary>
    [ExcludeFromCodeCoverage(Justification = "本物のデバイスを使う。各部品は Platform.Windows / Platform.Mac のテストで確かめる")]
    public static PlatformServices Create(IAppLogger logger)
    {
#if WINDOWS_PLATFORM
        return MusicSoftware.Platform.Windows.WindowsPlatform.Create(logger);
#else
        return MusicSoftware.Platform.Mac.MacPlatform.Create(logger, MacTempFolder);
#endif
    }
}
