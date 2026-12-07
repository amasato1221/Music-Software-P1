namespace MusicSoftware.Audio.Midi;

/// <summary>MIDI メッセージの種類</summary>
public enum MidiMessageType
{
    /// <summary>ノートオン（ベロシティ 1 以上）</summary>
    NoteOn,

    /// <summary>ノートオフ（ベロシティ 0 のノートオンを含む）</summary>
    NoteOff,

    /// <summary>コントロールチェンジ</summary>
    ControlChange,

    /// <summary>ピッチベンド</summary>
    PitchBend,

    /// <summary>プログラムチェンジ</summary>
    ProgramChange,
}

/// <summary>
/// MIDI メッセージ。
/// </summary>
/// <param name="Type">種類</param>
/// <param name="Channel">チャンネル（0～15。一般的な表記の 1～16 から 1 を引いた値）</param>
/// <param name="Data1">ノート番号／コントロール番号／プログラム番号</param>
/// <param name="Data2">ベロシティ／コントロール値（0～127）</param>
/// <param name="Value14">ピッチベンドの値（-8192～8191、中央が 0）。それ以外は 0</param>
/// <param name="TimestampMs">受信時刻（ミリ秒）</param>
public readonly record struct MidiMessage(MidiMessageType Type, int Channel, int Data1, int Data2, int Value14, long TimestampMs);
