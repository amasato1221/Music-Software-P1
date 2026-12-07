using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Sampler.IO;
using MusicSoftware.Sampler.Kits;

namespace MusicSoftware.Sampler;

/// <summary>
/// サンプラーモードの入口。シェル（App の ModeCatalog）はここからモードを作る。
/// </summary>
public static class SamplerMode
{
    /// <summary>モードID（設定の区画名にも使う）</summary>
    public const string Id = "sampler";

    /// <summary>タブに表示する名前</summary>
    public const string DisplayName = "サンプラー";

    /// <summary>説明</summary>
    public const string Description = "音声ファイルや録音を切り出してパッド・鍵盤で鳴らすサンプラー";

    /// <summary>タブの並び順（録音・エフェクトの右）</summary>
    public const int Order = 50;

    /// <summary>モードを作る。</summary>
    /// <param name="context">共通サービス</param>
    /// <param name="decoder">音声ファイルの読み込み（null なら WAV だけ）</param>
    /// <param name="kitDirectory">キットの保存先（null なら <see cref="KitDirectory"/>）</param>
    public static IModeModule Create(ModeContext context, ISampleFileDecoder? decoder = null, string? kitDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        var kits = new KitRepository(kitDirectory ?? KitDirectory, context.Logger);
        return new SamplerModeModule(context, kits, decoder ?? new WavSampleDecoder());
    }

    /// <summary>キットの置き場所（%APPDATA%\MusicSoftwareP1\samples）</summary>
    public static string KitDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MusicSoftwareP1", "samples");
}
