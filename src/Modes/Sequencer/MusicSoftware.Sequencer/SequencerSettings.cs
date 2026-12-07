namespace MusicSoftware.Sequencer;

/// <summary>シーケンサーの設定（settings.json の "sequencer" 区画）。</summary>
public sealed class SequencerSettings
{
    /// <summary>メトロノームを鳴らすか</summary>
    public bool Metronome { get; set; }

    /// <summary>録音の前に1小節のカウントインを入れるか</summary>
    public bool CountIn { get; set; } = true;

    /// <summary>メトロノームの音量（0～1）</summary>
    public float MetronomeVolume { get; set; } = 0.5f;

    /// <summary>グリッドの番号（Quantizer.Grids の位置）</summary>
    public int GridIndex { get; set; } = 2;

    /// <summary>WAV 書き出しのビット数（16 / 24）</summary>
    public int ExportBits { get; set; } = 16;
}
