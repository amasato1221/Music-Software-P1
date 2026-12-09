using MusicSoftware.Audio.Plugins;

namespace MusicSoftware.Synth.ViewModels;

/// <summary>シンセの設定（settings.json の "synth" 区画）。終了時に保存し、次回起動時に元に戻す。</summary>
public sealed class SynthSettings
{
    /// <summary>選んでいたプリセット名</summary>
    public string? PresetName { get; set; }

    /// <summary>PC キーボードのオクターブ</summary>
    public int Octave { get; set; } = 4;

    /// <summary>今の音色（JSON。プリセットから編集した内容も残す）</summary>
    public string? PatchJson { get; set; }

    /// <summary>プリセットから編集していたか</summary>
    public bool IsModified { get; set; }

    /// <summary>鍵盤1つでコードを鳴らすか</summary>
    public bool ChordEnabled { get; set; }

    /// <summary>コードの種類の記号（"m7" など。メジャーは空文字）</summary>
    public string? ChordSymbol { get; set; }

    /// <summary>転回形（0～2）</summary>
    public int ChordInversion { get; set; }

    /// <summary>使っていた VST3 楽器（内蔵シンセなら null）</summary>
    public Vst3PluginReference? Vst3Instrument { get; set; }
}
