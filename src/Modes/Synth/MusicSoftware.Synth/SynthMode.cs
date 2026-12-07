using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.Synth;

/// <summary>
/// シンセサイザーモードの入口。シェル（App の ModeCatalog）はここからモードを作る。
/// シンセサイザー担当は、実装ができたら Create が本物の IModeModule を返すように変更する。
/// </summary>
public static class SynthMode
{
    /// <summary>タブに表示する名前</summary>
    public const string DisplayName = "シンセサイザー";

    /// <summary>説明</summary>
    public const string Description = "鍵盤で音を鳴らすシンセサイザー（第2段階）";

    /// <summary>タブの並び順</summary>
    public const int Order = 20;

    /// <summary>モードを作る。</summary>
    /// <param name="context">共通サービス</param>
    public static IModeModule Create(ModeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // 実装ができるまでは「準備中」を表示する
        return new PlaceholderModeModule(ModeIds.Synth, DisplayName, Description, Order);
    }
}
