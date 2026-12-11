using MusicSoftware.Core.Modes;

namespace MusicSoftware.Core.Services;

/// <summary>
/// ほかのモード（パート分離の「音の切り出し」など）からサンプラーのパッドへ音声ファイルを送る中継。
/// App が全モードを作った後に <see cref="Connect"/> でサンプラーにつなぐ。サンプラーがなければ送れない。
/// </summary>
public sealed class SamplerImportProxy
{
    /// <summary>サンプラーのモードID</summary>
    public const string SamplerModeId = "sampler";

    /// <summary>本物の送り先（未設定なら null）</summary>
    public IAudioImportTarget? Target { get; set; }

    /// <summary>送れるか（サンプラーにつながっているか）</summary>
    public bool IsConnected => Target is not null;

    /// <summary>
    /// モードの中からサンプラー（ID が <see cref="SamplerModeId"/>・使える・音声ファイルを受け取れる）を探してつなぐ。
    /// 見つからなければつながっていない状態にする。
    /// </summary>
    public void Connect(IEnumerable<IModeModule> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        Target = modules.FirstOrDefault(m => m.Id == SamplerModeId && m.IsAvailable && m is IAudioImportTarget) as IAudioImportTarget;
    }

    /// <summary>
    /// 音声ファイルをサンプラーへ送る（サンプラーの選択中のパッドから順に入る）。送れたら true。
    /// </summary>
    public bool Import(IReadOnlyList<string> filePaths)
    {
        ArgumentNullException.ThrowIfNull(filePaths);
        if (Target is null || filePaths.Count == 0)
        {
            return false;
        }

        Target.ImportAudioFiles(filePaths);
        return true;
    }
}
