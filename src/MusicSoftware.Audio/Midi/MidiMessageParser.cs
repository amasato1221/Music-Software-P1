namespace MusicSoftware.Audio.Midi;

/// <summary>
/// 生の MIDI メッセージ（ステータスバイト＋データ2バイトを1つの整数にまとめたもの）を解読する。
/// 下位8ビット＝ステータス、次の8ビット＝データ1、その次の8ビット＝データ2。
/// </summary>
public static class MidiMessageParser
{
    /// <summary>解読する。対象外のメッセージ（システムメッセージなど）は null。</summary>
    public static MidiMessage? Parse(int rawMessage, long timestampMs)
    {
        int status = rawMessage & 0xFF;
        int data1 = (rawMessage >> 8) & 0x7F;
        int data2 = (rawMessage >> 16) & 0x7F;
        int channel = status & 0x0F;

        switch (status & 0xF0)
        {
            case 0x90:
                // ベロシティ 0 のノートオンはノートオフとして扱う（よくある送り方）
                return data2 > 0
                    ? new MidiMessage(MidiMessageType.NoteOn, channel, data1, data2, 0, timestampMs)
                    : new MidiMessage(MidiMessageType.NoteOff, channel, data1, 0, 0, timestampMs);
            case 0x80:
                return new MidiMessage(MidiMessageType.NoteOff, channel, data1, data2, 0, timestampMs);
            case 0xB0:
                return new MidiMessage(MidiMessageType.ControlChange, channel, data1, data2, 0, timestampMs);
            case 0xC0:
                return new MidiMessage(MidiMessageType.ProgramChange, channel, data1, 0, 0, timestampMs);
            case 0xE0:
                int value = ((data2 << 7) | data1) - 8192;
                return new MidiMessage(MidiMessageType.PitchBend, channel, data1, data2, value, timestampMs);
            default:
                return null;
        }
    }
}
