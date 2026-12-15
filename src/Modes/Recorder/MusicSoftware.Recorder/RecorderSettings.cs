using MusicSoftware.Recorder.Effects;
using MusicSoftware.Recorder.Recording;

namespace MusicSoftware.Recorder;

/// <summary>録音・エフェクトモードの設定（settings.json の "recorder" 区画）。モニターは安全のため保存しない（起動時は常に OFF）。</summary>
public sealed class RecorderSettings
{
    /// <summary>入力デバイスのID（null は既定のデバイス）</summary>
    public string? DeviceId { get; set; }

    /// <summary>サンプリング周波数</summary>
    public int SampleRate { get; set; } = RecordingFormat.Default.SampleRate;

    /// <summary>ビット数</summary>
    public int BitDepth { get; set; } = RecordingFormat.Default.BitDepth;

    /// <summary>チャンネル数</summary>
    public int Channels { get; set; } = RecordingFormat.Default.Channels;

    /// <summary>録音フォルダ（null は既定のフォルダ）</summary>
    public string? RecordingFolder { get; set; }

    /// <summary>チューナーを表示するか</summary>
    public bool TunerEnabled { get; set; } = true;

    /// <summary>試聴にエフェクトをかけるか</summary>
    public bool PreviewWithEffects { get; set; } = true;

    /// <summary>MP3 のビットレート（kbps）</summary>
    public int Mp3BitrateKbps { get; set; } = 192;

    /// <summary>エフェクトチェーン（null は既定の並び）</summary>
    public List<EffectState>? Effects { get; set; }

    /// <summary>録音中に音が割れた録音のパス（録音一覧の「割れ」の印。古い順、null は記録なし）</summary>
    public List<string>? ClippedRecordings { get; set; }

    /// <summary>録音の形式。選べない値が入っていたら既定値。</summary>
    public RecordingFormat GetFormat()
    {
        var format = new RecordingFormat(SampleRate, BitDepth, Channels);
        return format.IsSupported ? format : RecordingFormat.Default;
    }
}
