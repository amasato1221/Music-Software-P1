namespace MusicSoftware.Platform.Mac.Midi;

/// <summary>
/// MIDI のバイト列（CoreMIDI から届くもの）を1つずつのメッセージに分ける。
/// ランニングステータス（同じステータスの省略）に対応し、システムエクスクルーシブ・システムコモン・
/// リアルタイムメッセージは読み飛ばす。結果は NAudio と同じ形の数値（ステータス | データ1 &lt;&lt; 8 | データ2 &lt;&lt; 16）で返す。
/// </summary>
internal sealed class MidiByteStreamDecoder
{
    private int _status;
    private int _need;
    private int _count;
    private int _data1;
    private bool _inSysEx;

    /// <summary>バイト列を読む。メッセージがそろうたびに <paramref name="onMessage"/> を呼ぶ。</summary>
    public void Feed(ReadOnlySpan<byte> bytes, Action<int> onMessage)
    {
        foreach (byte b in bytes)
        {
            if (b >= 0xF8)
            {
                // リアルタイム（クロックなど）はどこに挟まってもよく、状態を変えない
                continue;
            }

            if (b >= 0x80)
            {
                StartStatus(b);
                continue;
            }

            if (_inSysEx || _status == 0)
            {
                continue;
            }

            if (_count == 0)
            {
                _data1 = b;
                _count = 1;
                if (_need == 1)
                {
                    Complete(b, 0, onMessage);
                }
            }
            else
            {
                Complete(_data1, b, onMessage);
            }
        }
    }

    /// <summary>ステータスに続くデータの数</summary>
    internal static int DataLength(int status) => (status & 0xF0) switch
    {
        0xC0 or 0xD0 => 1,
        0xF0 => status switch
        {
            0xF1 or 0xF3 => 1,
            0xF2 => 2,
            _ => 0,
        },
        _ => 2,
    };

    private void StartStatus(byte b)
    {
        _count = 0;
        if (b == 0xF0)
        {
            _inSysEx = true;
            _status = 0;
            return;
        }

        _inSysEx = false;
        if (b == 0xF7)
        {
            _status = 0;
            return;
        }

        _need = DataLength(b);
        // データのないシステムコモン（チューンリクエストなど）は何もしない
        _status = _need == 0 ? 0 : b;
    }

    private void Complete(int data1, int data2, Action<int> onMessage)
    {
        _count = 0;
        if (_status >= 0xF0)
        {
            // システムコモンは使わない。ランニングステータスも続かない
            _status = 0;
            return;
        }

        onMessage(_status | (data1 << 8) | (data2 << 16));
    }
}
