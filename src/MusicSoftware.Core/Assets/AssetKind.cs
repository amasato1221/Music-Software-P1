namespace MusicSoftware.Core.Assets;

/// <summary>素材ブラウザで扱う素材の種類。</summary>
public enum AssetKind
{
    /// <summary>ループ（くり返して使う短いフレーズの音声）</summary>
    Loop,

    /// <summary>ワンショット（ドラムの1打など単発の音声）</summary>
    OneShot,

    /// <summary>長い音声（曲・録音など、ループにもワンショットにも当たらないもの）</summary>
    LongAudio,

    /// <summary>シンセの音色（プリセット）</summary>
    SynthPreset,

    /// <summary>サンプラーのキット</summary>
    SamplerKit,

    /// <summary>エフェクトのプリセット（録音・エフェクトのエフェクトチェーン）</summary>
    EffectPreset,
}

/// <summary>素材の種類に関する判定。</summary>
public static class AssetKinds
{
    /// <summary>音声ファイルの種類か（ループ・ワンショット・長い音声）</summary>
    public static bool IsAudio(AssetKind kind) => kind is AssetKind.Loop or AssetKind.OneShot or AssetKind.LongAudio;

    /// <summary>画面に出す名前。</summary>
    public static string DisplayName(AssetKind kind) => kind switch
    {
        AssetKind.Loop => "ループ",
        AssetKind.OneShot => "ワンショット",
        AssetKind.LongAudio => "長い音声",
        AssetKind.SynthPreset => "シンセ音色",
        AssetKind.SamplerKit => "サンプラーキット",
        AssetKind.EffectPreset => "エフェクト",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
