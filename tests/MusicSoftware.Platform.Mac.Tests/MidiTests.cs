using MusicSoftware.Platform.Mac.Midi;

namespace MusicSoftware.Platform.Mac.Tests;

/// <summary>CoreMIDI から届くバイト列・パケットの分解のテスト。</summary>
public unsafe class MidiTests
{
    private static List<int> Decode(params byte[] bytes)
    {
        var list = new List<int>();
        new MidiByteStreamDecoder().Feed(bytes, list.Add);
        return list;
    }

    [Fact]
    public void ノートオンは_ステータスとデータ2つで1つになる()
    {
        Assert.Equal(new[] { 0x90 | (60 << 8) | (100 << 16) }, Decode(0x90, 60, 100));
    }

    [Fact]
    public void ランニングステータスでは_ステータスを省いた続きも読む()
    {
        Assert.Equal(
            new[] { 0x91 | (60 << 8) | (100 << 16), 0x91 | (64 << 8) | (0 << 16) },
            Decode(0x91, 60, 100, 64, 0));
    }

    [Fact]
    public void データ1つのメッセージ_プログラムチェンジ()
    {
        Assert.Equal(new[] { 0xC2 | (5 << 8), 0xC2 | (6 << 8) }, Decode(0xC2, 5, 6));
    }

    [Fact]
    public void リアルタイムは_間に挟まっても読み飛ばす()
    {
        Assert.Equal(new[] { 0x90 | (60 << 8) | (100 << 16) }, Decode(0x90, 0xF8, 60, 0xFE, 100));
    }

    [Fact]
    public void システムエクスクルーシブは_終わりまで読み飛ばす()
    {
        Assert.Equal(new[] { 0x80 | (60 << 8) | (64 << 16) }, Decode(0xF0, 0x7E, 0x01, 0x02, 0xF7, 0x80, 60, 64));
    }

    [Fact]
    public void システムエクスクルーシブの後は_ランニングステータスが切れる()
    {
        Assert.Single(Decode(0x90, 60, 100, 0xF0, 0x01, 0xF7, 61, 100));
    }

    [Fact]
    public void 終わりのないシステムエクスクルーシブの途中で_次のステータスが来たら読み直す()
    {
        Assert.Equal(new[] { 0xB0 | (7 << 8) | (90 << 16) }, Decode(0xF0, 0x01, 0xB0, 7, 90));
    }

    [Theory]
    [InlineData(0xF1, new byte[] { 0x10 })]
    [InlineData(0xF2, new byte[] { 0x10, 0x20 })]
    [InlineData(0xF3, new byte[] { 0x10 })]
    [InlineData(0xF6, new byte[] { })]
    public void システムコモンは_使わず_ランニングステータスも切れる(byte status, byte[] data)
    {
        var bytes = new List<byte> { 0x90, 60, 100, status };
        bytes.AddRange(data);
        bytes.AddRange(new byte[] { 61, 100 });
        Assert.Single(Decode(bytes.ToArray()));
    }

    [Fact]
    public void ステータスの前のデータは_読み飛ばす()
    {
        Assert.Empty(Decode(60, 100));
    }

    [Theory]
    [InlineData(0x80, 2)]
    [InlineData(0xB0, 2)]
    [InlineData(0xC0, 1)]
    [InlineData(0xD0, 1)]
    [InlineData(0xE0, 2)]
    [InlineData(0xF1, 1)]
    [InlineData(0xF2, 2)]
    [InlineData(0xF3, 1)]
    [InlineData(0xF6, 0)]
    public void ステータスに続くデータの数(int status, int expected)
    {
        Assert.Equal(expected, MidiByteStreamDecoder.DataLength(status));
    }

    [Theory]
    [InlineData(100u, false, 100u)]
    [InlineData(100u, true, 100u)]
    [InlineData(101u, true, 104u)]
    [InlineData(103u, true, 104u)]
    public void 次のパケットの位置は_Appleシリコンでは4バイト境界にそろえる(uint end, bool align, uint expected)
    {
        Assert.Equal((nuint)expected, MidiPacketList.NextPacketAddress(end, align));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void パケットの一覧を順に読む(bool alignTo4)
    {
        // パケット数 2、1つ目は3バイト、2つ目は2バイト
        var bytes = new List<byte>();
        bytes.AddRange(BitConverter.GetBytes(2u));
        bytes.AddRange(BitConverter.GetBytes(0UL));
        bytes.AddRange(BitConverter.GetBytes((ushort)3));
        bytes.AddRange(new byte[] { 0x90, 60, 100 });
        byte[] buffer = new byte[64];
        bytes.CopyTo(buffer);
        var packets = new List<byte[]>();
        fixed (byte* p = buffer)
        {
            nuint second = MidiPacketList.NextPacketAddress((nuint)(p + bytes.Count), alignTo4);
            int offset = (int)(second - (nuint)p);
            BitConverter.GetBytes(0UL).CopyTo(buffer, offset);
            BitConverter.GetBytes((ushort)2).CopyTo(buffer, offset + 8);
            buffer[offset + 10] = 0xC0;
            buffer[offset + 11] = 5;
            MidiPacketList.Read(p, alignTo4, data => packets.Add(data.ToArray()));
        }

        Assert.Equal(2, packets.Count);
        Assert.Equal(new byte[] { 0x90, 60, 100 }, packets[0]);
        Assert.Equal(new byte[] { 0xC0, 5 }, packets[1]);
    }

    [Theory]
    [InlineData(new string[0], null, -1)]
    [InlineData(new string[0], "A", -1)]
    [InlineData(new[] { "A", "B" }, null, 0)]
    [InlineData(new[] { "A", "B" }, "B", 1)]
    [InlineData(new[] { "A", "B" }, "C", -1)]
    public void 開くデバイスの選び方(string[] devices, string? name, int expected)
    {
        Assert.Equal(expected, MidiDeviceChoice.IndexOf(devices, name));
    }
}
