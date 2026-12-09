using System.Text;

namespace MusicSoftware.Audio.Tests.SoundFonts;

/// <summary>
/// テスト用の小さな SoundFont（.sf2）を作る。どの音色も同じ1つの楽器（ループするサイン波）を鳴らす。
/// </summary>
internal static class TestSoundFont
{
    private const int SampleLength = 2000;
    private const int SampleRate = 44100;

    /// <summary>音色（バンク・番号・名前）を指定して .sf2 のバイト列を作る。</summary>
    public static byte[] Build(params (int Bank, int Program, string Name)[] presets)
    {
        byte[] info = List("INFO",
            Chunk("ifil", Bytes(w => { w.Write((ushort)2); w.Write((ushort)1); })),
            Chunk("isng", Encoding.ASCII.GetBytes("EMU8000\0")),
            Chunk("INAM", Encoding.ASCII.GetBytes("Test\0\0")));

        // ループするサイン波（440Hz 付近）＋決まりの 46 個の無音
        byte[] smpl = Bytes(w =>
        {
            for (int i = 0; i < SampleLength + 46; i++)
            {
                double value = i < SampleLength ? Math.Sin(2 * Math.PI * i * 441.0 / SampleRate) * 20000 : 0;
                w.Write((short)value);
            }
        });
        byte[] sdta = List("sdta", Chunk("smpl", smpl));

        int n = presets.Length;
        byte[] phdr = Bytes(w =>
        {
            for (int i = 0; i < n; i++)
            {
                WriteName(w, presets[i].Name);
                w.Write((ushort)presets[i].Program);
                w.Write((ushort)presets[i].Bank);
                w.Write((ushort)i);
                w.Write(0u);
                w.Write(0u);
                w.Write(0u);
            }

            WriteName(w, "EOP");
            w.Write((ushort)0);
            w.Write((ushort)0);
            w.Write((ushort)n);
            w.Write(0u);
            w.Write(0u);
            w.Write(0u);
        });

        // 音色ごとに1つの区分（楽器0を使う）
        byte[] pbag = Bytes(w =>
        {
            for (int i = 0; i <= n; i++)
            {
                w.Write((ushort)i);
                w.Write((ushort)0);
            }
        });
        byte[] pmod = new byte[10];
        byte[] pgen = Bytes(w =>
        {
            for (int i = 0; i < n; i++)
            {
                w.Write((ushort)41); // instrument
                w.Write((ushort)0);
            }

            w.Write(0u);
        });
        byte[] inst = Bytes(w =>
        {
            WriteName(w, "Sine");
            w.Write((ushort)0);
            WriteName(w, "EOI");
            w.Write((ushort)1);
        });
        byte[] ibag = Bytes(w =>
        {
            w.Write((ushort)0);
            w.Write((ushort)0);
            w.Write((ushort)2);
            w.Write((ushort)0);
        });
        byte[] imod = new byte[10];
        byte[] igen = Bytes(w =>
        {
            w.Write((ushort)54); // sampleModes = ループ
            w.Write((ushort)1);
            w.Write((ushort)53); // sampleID（最後に置く決まり）
            w.Write((ushort)0);
            w.Write(0u);
        });
        byte[] shdr = Bytes(w =>
        {
            WriteName(w, "Sine");
            w.Write(0u);
            w.Write((uint)SampleLength);
            w.Write(100u);
            w.Write(100u + 1800u);
            w.Write((uint)SampleRate);
            w.Write((byte)69);
            w.Write((sbyte)0);
            w.Write((ushort)0);
            w.Write((ushort)1);
            WriteName(w, "EOS");
            w.Write(new byte[26]);
        });
        byte[] pdta = List("pdta",
            Chunk("phdr", phdr), Chunk("pbag", pbag), Chunk("pmod", pmod), Chunk("pgen", pgen),
            Chunk("inst", inst), Chunk("ibag", ibag), Chunk("imod", imod), Chunk("igen", igen), Chunk("shdr", shdr));

        return Riff("sfbk", info, sdta, pdta);
    }

    /// <summary>RIFF ファイルを組み立てる。</summary>
    public static byte[] Riff(string form, params byte[][] chunks) =>
        Chunk("RIFF", Encoding.ASCII.GetBytes(form).Concat(chunks.SelectMany(c => c)).ToArray());

    /// <summary>LIST チャンクを組み立てる。</summary>
    public static byte[] List(string type, params byte[][] chunks) =>
        Chunk("LIST", Encoding.ASCII.GetBytes(type).Concat(chunks.SelectMany(c => c)).ToArray());

    /// <summary>チャンク（ID・大きさ・中身、奇数なら1バイト詰める）を組み立てる。</summary>
    public static byte[] Chunk(string id, byte[] data) => Bytes(w =>
    {
        w.Write(Encoding.ASCII.GetBytes(id));
        w.Write((uint)data.Length);
        w.Write(data);
        if ((data.Length & 1) == 1)
        {
            w.Write((byte)0);
        }
    });

    /// <summary>一時ファイルに書いてパスを返す。</summary>
    public static string WriteTemp(byte[] data)
    {
        string path = Path.Combine(Path.GetTempPath(), $"ms-sf2-{Guid.NewGuid():N}.sf2");
        File.WriteAllBytes(path, data);
        return path;
    }

    private static byte[] Bytes(Action<BinaryWriter> write)
    {
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true))
        {
            write(w);
        }

        return ms.ToArray();
    }

    private static void WriteName(BinaryWriter w, string name)
    {
        var bytes = new byte[20];
        Encoding.ASCII.GetBytes(name, 0, Math.Min(name.Length, 19), bytes, 0);
        w.Write(bytes);
    }
}
