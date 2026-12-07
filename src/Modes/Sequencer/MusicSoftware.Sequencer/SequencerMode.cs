using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.Sequencer;

/// <summary>
/// シーケンサーモードの入口。シェル（App の ModeCatalog）はここからモードを作る。
/// シーケンサー担当は、実装ができたら Create が本物の IModeModule を返すように変更する。
/// </summary>
public static class SequencerMode
{
    /// <summary>タブに表示する名前</summary>
    public const string DisplayName = "シーケンサー";

    /// <summary>説明</summary>
    public const string Description = "ピアノロールによる打ち込み（第3段階）";

    /// <summary>タブの並び順</summary>
    public const int Order = 30;

    /// <summary>モードを作る。</summary>
    /// <param name="context">共通サービス</param>
    public static IModeModule Create(ModeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // 実装ができるまでは「準備中」を表示する
        return new PlaceholderModeModule(ModeIds.Sequencer, DisplayName, Description, Order);
    }
}
