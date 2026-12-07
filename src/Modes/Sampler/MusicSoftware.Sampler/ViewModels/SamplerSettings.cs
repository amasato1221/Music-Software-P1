namespace MusicSoftware.Sampler.ViewModels;

/// <summary>サンプラーの設定（settings.json の "sampler" 区画）。</summary>
public sealed class SamplerSettings
{
    /// <summary>最後に開いた・保存したキットの名前</summary>
    public string? LastKit { get; set; }

    /// <summary>選択していたパッド（0～15）</summary>
    public int SelectedPad { get; set; }

    /// <summary>PC キーボードのオクターブ</summary>
    public int Octave { get; set; } = 4;
}
