using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Synth.Presets;

namespace MusicSoftware.Synth;

/// <summary>
/// シンセサイザーモードの入口。シェル（App の ModeCatalog）はここからモードを作る。
/// Create はシンセサイザーモード本体（<see cref="SynthModeModule"/>）を返す。
/// </summary>
public static class SynthMode
{
    /// <summary>タブに表示する名前</summary>
    public const string DisplayName = "シンセサイザー";

    /// <summary>説明</summary>
    public const string Description = "鍵盤・PC キーボード・MIDI キーボードで演奏するシンセサイザー";

    /// <summary>タブの並び順</summary>
    public const int Order = 20;

    /// <summary>モードを作る。</summary>
    /// <param name="context">共通サービス</param>
    public static IModeModule Create(ModeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new SynthModeModule(context, new PresetRepository(PresetDirectory, context.Logger));
    }

    /// <summary>利用者のプリセットの置き場所（%APPDATA%\MusicSoftwareP1\presets\synth）</summary>
    public static string PresetDirectory => Path.Combine(
        AppPaths.Current.RoamingData, "presets", "synth");

    /// <summary>シンセの音を録った WAV の置き場所（ミュージック\MusicSoftwareP1\シンセ録音）</summary>
    public static string RecordingDirectory => Path.Combine(AppPaths.Current.Music, "シンセ録音");
}
