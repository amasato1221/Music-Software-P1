using System.Text;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Player.Separation.Transcription;

/// <summary>
/// MIDI ノートのトラックを標準 MIDI ファイル（フォーマット1）に書き出す。
/// 1つ目のトラックにテンポと拍子（4/4）、2つ目以降に各トラック。ドラムは10チャンネル、それ以外は1チャンネルから順に使う。
/// ドラム以外は、音色名から求めた GM の音色番号（<see cref="PitchedProfile.GmProgramFor"/>）を最初に書く（求まらなければ書かない）。
/// </summary>
public static class StandardMidiWriter
{
    /// <summary>4分音符のティック数</summary>
    public const int TicksPerQuarter = 480;

    /// <summary>ドラムのチャンネル（0 始まりで 9 ＝ 10チャンネル）</summary>
    public const int DrumChannel = 9;

    /// <summary>書き出す。</summary>
    /// <param name="stream">書き込み先（閉じない）</param>
    /// <param name="tempo">テンポ（BPM）</param>
    /// <param name="tracks">トラック</param>
    public static void Write(Stream stream, double tempo, IReadOnlyList<NoteTrackImport> tracks)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(tracks);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tempo);

        WriteChunk(stream, "MThd", [0, 1, .. Be16(tracks.Count + 1), .. Be16(TicksPerQuarter)]);

        int microseconds = (int)Math.Round(60_000_000 / tempo);
        var conductor = new List<byte>();
        conductor.AddRange([0x00, 0xFF, 0x51, 0x03, (byte)(microseconds >> 16), (byte)(microseconds >> 8), (byte)microseconds]);
        conductor.AddRange([0x00, 0xFF, 0x58, 0x04, 0x04, 0x02, 0x18, 0x08]);
        conductor.AddRange(EndOfTrack);
        WriteChunk(stream, "MTrk", conductor.ToArray());

        int nextChannel = 0;
        foreach (NoteTrackImport track in tracks)
        {
            int channel;
            if (track.IsDrum)
            {
                channel = DrumChannel;
            }
            else
            {
                channel = nextChannel;
                nextChannel = (nextChannel + 1) % 16;
                if (nextChannel == DrumChannel)
                {
                    nextChannel++;
                }
            }

            WriteChunk(stream, "MTrk", TrackBytes(track, channel));
        }
    }

    /// <summary>トラック1つ分のイベント</summary>
    internal static byte[] TrackBytes(NoteTrackImport track, int channel)
    {
        var bytes = new List<byte>();
        byte[] name = Encoding.UTF8.GetBytes(track.Name);
        bytes.AddRange([0x00, 0xFF, 0x03]);
        bytes.AddRange(VariableLength(name.Length));
        bytes.AddRange(name);

        if (!track.IsDrum && PitchedProfile.GmProgramFor(track.InstrumentPreset) is { } program)
        {
            bytes.AddRange([0x00, (byte)(0xC0 | channel), (byte)program]);
        }

        // （ティック, 0=オフ 1=オン, ノート, 強さ）。同じティックではオフを先にする
        var events = new List<(long Tick, int On, int Note, int Velocity)>();
        foreach (ImportedNote note in track.Notes)
        {
            long start = (long)Math.Round(Math.Max(0, note.StartBeat) * TicksPerQuarter);
            long length = Math.Max(1, (long)Math.Round(note.LengthBeats * TicksPerQuarter));
            int number = Math.Clamp(note.Note, 0, 127);
            events.Add((start, 1, number, Math.Clamp(note.Velocity, 1, 127)));
            events.Add((start + length, 0, number, 0));
        }

        long last = 0;
        foreach ((long tick, int on, int number, int velocity) in events.OrderBy(e => e.Tick).ThenBy(e => e.On).ThenBy(e => e.Note))
        {
            bytes.AddRange(VariableLength(tick - last));
            last = tick;
            bytes.Add((byte)((on == 1 ? 0x90 : 0x80) | channel));
            bytes.Add((byte)number);
            bytes.Add((byte)velocity);
        }

        bytes.AddRange(EndOfTrack);
        return bytes.ToArray();
    }

    /// <summary>可変長の数値（7ビットずつ、続きがあれば最上位ビットを立てる）</summary>
    internal static byte[] VariableLength(long value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        var result = new List<byte> { (byte)(value & 0x7F) };
        value >>= 7;
        while (value > 0)
        {
            result.Insert(0, (byte)((value & 0x7F) | 0x80));
            value >>= 7;
        }

        return result.ToArray();
    }

    private static readonly byte[] EndOfTrack = [0x00, 0xFF, 0x2F, 0x00];

    private static byte[] Be16(int value) => [(byte)(value >> 8), (byte)value];

    private static void WriteChunk(Stream stream, string id, byte[] data)
    {
        stream.Write(Encoding.ASCII.GetBytes(id));
        stream.Write([(byte)(data.Length >> 24), (byte)(data.Length >> 16), (byte)(data.Length >> 8), (byte)data.Length]);
        stream.Write(data);
    }
}
