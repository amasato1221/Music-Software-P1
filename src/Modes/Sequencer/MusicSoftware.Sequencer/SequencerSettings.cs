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

    /// <summary>ピアノロールの鍵盤と選んだ音にノート番号（C4＝60）を表示するか</summary>
    public bool ShowNoteNumbers { get; set; }

    /// <summary>ピアノロールに他のトラックを薄く重ねる範囲（GhostTrackMode の名前。null・不明なら「ドラム以外」）</summary>
    public string? GhostTracks { get; set; }

    /// <summary>ピアノロールの下にチャンネルラックを並べて表示するか</summary>
    public bool ShowRackBelowRoll { get; set; } = true;

    /// <summary>トラック一覧を縮小表示にするか（音量・パンの行を隠して1トラック1行にする。Issue #117）</summary>
    public bool CompactTrackList { get; set; }

    /// <summary>ピアノロールの下のチャンネルラックの高さ（画面の単位）</summary>
    public double RackHeight { get; set; } = 180;

    /// <summary>グリッドの番号（Quantizer.Grids の位置）</summary>
    public int GridIndex { get; set; } = 2;

    /// <summary>WAV 書き出しのビット数（16 / 24）</summary>
    public int ExportBits { get; set; } = 16;

    /// <summary>書き出しの形式（AudioFormat の名前。null なら ExportBits から決める＝以前の設定の引き継ぎ）</summary>
    public string? ExportFormat { get; set; }

    /// <summary>MP3 のビットレート（kbps）</summary>
    public int Mp3BitrateKbps { get; set; } = 192;

    /// <summary>16bit に落とすときディザをかけるか</summary>
    public bool ExportDither { get; set; } = true;

    /// <summary>トラックごと（ステム）に書き出すか</summary>
    public bool ExportStems { get; set; }

    /// <summary>書き出すファイルの周波数（44100 / 48000。Issue #179）</summary>
    public int ExportSampleRate { get; set; } = 48000;

    /// <summary>書き出しの最後に残す余韻（秒。Issue #179）</summary>
    public double ExportTailSeconds { get; set; } = 2;

    /// <summary>書き出すファイルに書き込む作者名（Issue #179。曲名は毎回ファイル名から）</summary>
    public string ExportArtist { get; set; } = string.Empty;

    /// <summary>マスタリング補助をかけるか</summary>
    public bool MasteringEnabled { get; set; }

    /// <summary>マスタリング補助のキャラクター（MasteringCharacter の名前）</summary>
    public string MasteringCharacter { get; set; } = "Balanced";

    /// <summary>マスタリング補助のかかり具合（0～100%）</summary>
    public int MasteringAmount { get; set; } = 50;

    /// <summary>マスタリング補助の目標ラウドネス（LUFS）</summary>
    public double MasteringTargetLufs { get; set; } = -14;

    /// <summary>再生中にマスタリング補助を試聴するか（ミキサー画面の上の行。設定は上の3つを書き出しと共有）</summary>
    public bool MasteringPreviewEnabled { get; set; }

    /// <summary>音声トラックへの録音に使う入力デバイスの ID（null は既定のデバイス）</summary>
    public string? AudioInputDeviceId { get; set; }

    /// <summary>音声トラックへの録音をステレオにするか（false はモノラル）</summary>
    public bool AudioRecordStereo { get; set; }

    /// <summary>音声トラックへの録音の遅れの補正（ミリ秒、0～500）</summary>
    public int AudioRecordLatencyMs { get; set; }
}
