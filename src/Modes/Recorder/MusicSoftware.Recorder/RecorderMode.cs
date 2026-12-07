using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.Recorder;

/// <summary>
/// 録音・エフェクトモードの入口。シェル（App の ModeCatalog）はここからモードを作る。
/// 録音・エフェクト担当は、実装ができたら Create が本物の IModeModule を返すように変更する。
/// </summary>
public static class RecorderMode
{
    /// <summary>タブに表示する名前</summary>
    public const string DisplayName = "録音・エフェクト";

    /// <summary>説明</summary>
    public const string Description = "マイク録音とエフェクト（第4段階）";

    /// <summary>タブの並び順</summary>
    public const int Order = 40;

    /// <summary>モードを作る。</summary>
    /// <param name="context">共通サービス</param>
    public static IModeModule Create(ModeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // 実装ができるまでは「準備中」を表示する
        return new PlaceholderModeModule(ModeIds.Recorder, DisplayName, Description, Order);
    }
}
