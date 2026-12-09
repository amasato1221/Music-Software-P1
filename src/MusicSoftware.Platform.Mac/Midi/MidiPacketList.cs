using System.Runtime.CompilerServices;

namespace MusicSoftware.Platform.Mac.Midi;

/// <summary>
/// CoreMIDI の MIDIPacketList を読む。並びは
/// 「パケット数（4バイト）」の後に「時刻（8バイト）・長さ（2バイト）・データ」が続く（4バイト詰め）。
/// Apple シリコンでは次のパケットが4バイト境界にそろえられる。
/// </summary>
internal static unsafe class MidiPacketList
{
    private const int HeaderSize = 4;
    private const int TimeStampSize = 8;
    private const int LengthSize = 2;

    /// <summary>パケットを順に読み、データ部分を <paramref name="onPacket"/> に渡す。</summary>
    /// <param name="list">MIDIPacketList の先頭</param>
    /// <param name="alignTo4">次のパケットを4バイト境界にそろえるか（Apple シリコン）</param>
    /// <param name="onPacket">データを受け取る</param>
    public static void Read(byte* list, bool alignTo4, Action<ReadOnlySpan<byte>> onPacket)
    {
        uint count = Unsafe.ReadUnaligned<uint>(list);
        byte* packet = list + HeaderSize;
        for (uint i = 0; i < count; i++)
        {
            ushort length = Unsafe.ReadUnaligned<ushort>(packet + TimeStampSize);
            byte* data = packet + TimeStampSize + LengthSize;
            onPacket(new ReadOnlySpan<byte>(data, length));
            packet = (byte*)NextPacketAddress((nuint)(data + length), alignTo4);
        }
    }

    /// <summary>次のパケットの位置（MIDIPacketNext と同じ計算）</summary>
    /// <param name="dataEnd">今のパケットのデータの終わり</param>
    /// <param name="alignTo4">4バイト境界にそろえるか</param>
    public static nuint NextPacketAddress(nuint dataEnd, bool alignTo4) =>
        alignTo4 ? (dataEnd + 3) & ~(nuint)3 : dataEnd;
}
