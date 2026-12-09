using MusicSoftware.Core.Services;
using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Tests.Separation.Transcription;

public sealed class StandardMidiWriterTests
{
    /// <summary>チャンクに分ける（ID と中身）</summary>
    private static List<(string Id, byte[] Data)> Chunks(byte[] bytes)
    {
        var list = new List<(string, byte[])>();
        int i = 0;
        while (i < bytes.Length)
        {
            string id = System.Text.Encoding.ASCII.GetString(bytes, i, 4);
            int length = (bytes[i + 4] << 24) | (bytes[i + 5] << 16) | (bytes[i + 6] << 8) | bytes[i + 7];
            list.Add((id, bytes[(i + 8)..(i + 8 + length)]));
            i += 8 + length;
        }

        return list;
    }

    [Fact]
    public void ヘッダーとテンポのトラック()
    {
        var stream = new MemoryStream();
        StandardMidiWriter.Write(stream, 120, [new NoteTrackImport("A", null, false, [])]);
        var chunks = Chunks(stream.ToArray());
        Assert.Equal(["MThd", "MTrk", "MTrk"], chunks.Select(c => c.Id));
        Assert.Equal(new byte[] { 0, 1, 0, 2, 0x01, 0xE0 }, chunks[0].Data); // フォーマット1、2トラック、480
        // 500000 マイクロ秒（120 BPM）、4/4、終わり
        Assert.Equal(new byte[] { 0, 0xFF, 0x51, 3, 0x07, 0xA1, 0x20, 0, 0xFF, 0x58, 4, 4, 2, 0x18, 8, 0, 0xFF, 0x2F, 0 }, chunks[1].Data);
    }

    [Fact]
    public void 音符はオンとオフ_同じ時刻はオフを先に()
    {
        var track = new NoteTrackImport("ベ", null, false,
        [
            new ImportedNote(1, 1, 40, 100),
            new ImportedNote(0, 1, 41, 200), // 強さは 127 に
            new ImportedNote(-1, 0, 300, 0), // 位置は 0、長さは 1 ティック、ノートは 127、強さは 1
        ]);
        byte[] data = StandardMidiWriter.TrackBytes(track, 2);
        byte[] name = System.Text.Encoding.UTF8.GetBytes("ベ");
        byte[] expected =
        [
            0, 0xFF, 0x03, (byte)name.Length, .. name,
            0, 0x92, 41, 127,
            0, 0x92, 127, 1,
            1, 0x82, 127, 0,
            0x83, 0x5F, 0x82, 41, 0, // 480-1 = 479 ティック後（可変長 0x83 0x5F）
            0, 0x92, 40, 100,
            0x83, 0x60, 0x82, 40, 0,
            0, 0xFF, 0x2F, 0,
        ];
        Assert.Equal(expected, data);
    }

    [Fact]
    public void ドラムは10チャンネル_それ以外は1から順に10を飛ばす()
    {
        var tracks = new List<NoteTrackImport> { new("D", null, true, [new ImportedNote(0, 1, 36, 100)]) };
        for (int i = 0; i < 17; i++)
        {
            tracks.Add(new NoteTrackImport("T" + i, null, false, [new ImportedNote(0, 1, 60, 100)]));
        }

        var stream = new MemoryStream();
        StandardMidiWriter.Write(stream, 100, tracks);
        var channels = Chunks(stream.ToArray()).Skip(2)
            .Select(c => c.Data.First(b => (b & 0xF0) == 0x90) & 0x0F)
            .ToList();
        Assert.Equal(StandardMidiWriter.DrumChannel, channels[0]);
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7, 8, 10, 11, 12, 13, 14, 15, 0, 1], channels.Skip(1));
    }

    [Theory]
    [InlineData(0L, new byte[] { 0 })]
    [InlineData(127L, new byte[] { 0x7F })]
    [InlineData(128L, new byte[] { 0x81, 0x00 })]
    [InlineData(16383L, new byte[] { 0xFF, 0x7F })]
    [InlineData(16384L, new byte[] { 0x81, 0x80, 0x00 })]
    public void 可変長の数値(long value, byte[] expected) => Assert.Equal(expected, StandardMidiWriter.VariableLength(value));

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => StandardMidiWriter.Write(null!, 120, []));
        Assert.Throws<ArgumentNullException>(() => StandardMidiWriter.Write(new MemoryStream(), 120, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => StandardMidiWriter.Write(new MemoryStream(), 0, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => StandardMidiWriter.VariableLength(-1));
    }
}
