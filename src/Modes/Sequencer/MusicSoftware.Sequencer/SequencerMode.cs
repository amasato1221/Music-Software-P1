using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.Sequencer;

/// <summary>
/// シーケンサーモードの入口。シェル（App の ModeCatalog）はここからモードを作る。
/// </summary>
public static class SequencerMode
{
    /// <summary>タブに表示する名前</summary>
    public const string DisplayName = "シーケンサー";

    /// <summary>説明</summary>
    public const string Description = "ピアノロールによる打ち込み・MIDI・WAV 書き出し（第3段階）";

    /// <summary>タブの並び順</summary>
    public const int Order = 30;

    /// <summary>モードを作る。</summary>
    /// <param name="context">共通サービス</param>
    public static IModeModule Create(ModeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new SequencerModule(context);
    }

    /// <summary>内蔵ドラムの音の置き場所（アプリと同じフォルダの Drums。インストール時に一緒に入る）</summary>
    public static string BuiltInDrumDirectory => Path.Combine(AppContext.BaseDirectory, "Drums");

    /// <summary>取り込んだドラムの音の置き場所（%APPDATA%\MusicSoftwareP1\drums）</summary>
    public static string UserDrumDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MusicSoftwareP1", "drums");
}
