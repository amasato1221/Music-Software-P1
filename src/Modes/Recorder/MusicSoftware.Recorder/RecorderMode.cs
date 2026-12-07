using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Recorder.Platform;

namespace MusicSoftware.Recorder;

/// <summary>
/// 録音・エフェクトモードの入口。シェル（App の ModeCatalog）は画面側の RecorderModeViewFactory からここを呼ぶ。
/// </summary>
public static class RecorderMode
{
    /// <summary>タブに表示する名前</summary>
    public const string DisplayName = "録音・エフェクト";

    /// <summary>説明</summary>
    public const string Description = "マイク録音とエフェクト（第4段階）";

    /// <summary>タブの並び順</summary>
    public const int Order = 40;

    /// <summary>モードを作る（どの OS でも動く既定の構成。WAV のみ、ごみ箱・MP3 は使えない）。</summary>
    /// <param name="context">共通サービス</param>
    public static IModeModule Create(ModeContext context) => Create(context, RecorderPlatform.CreateDefault());

    /// <summary>モードを作る（Windows では画面側がごみ箱・MP3・各種形式の読み込みを渡す）。</summary>
    /// <param name="context">共通サービス</param>
    /// <param name="platform">OS に依存するサービス</param>
    public static IModeModule Create(ModeContext context, RecorderPlatform platform)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(platform);
        return new RecorderModule(context, platform);
    }
}
