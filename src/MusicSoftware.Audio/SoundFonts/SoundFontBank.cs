using System.Text;
using MeltySynth;

namespace MusicSoftware.Audio.SoundFonts;

/// <summary>SoundFont の中の音色の見出し（音の波形は読まない）。</summary>
/// <param name="Bank">バンク番号（0=楽器、128=ドラムキット）</param>
/// <param name="Program">音色番号</param>
/// <param name="Name">ファイル内の音色名（英語）</param>
public sealed record SoundFontPresetHeader(int Bank, int Program, string Name);

/// <summary>
/// SoundFont（.sf2）1つ。音色の一覧は見出しだけを読んで作り（軽い）、音の波形は最初に鳴らすときに1回だけ読み込んで共有する。
/// 一覧に出すのは GM の楽器（バンク0）とドラムキット（バンク128）だけ。スレッド安全。
/// </summary>
public sealed class SoundFontBank
{
    /// <summary>ドラムキットのバンク番号</summary>
    public const int DrumBank = 128;

    private const int PresetHeaderSize = 38;

    private readonly object _lock = new();
    private IReadOnlyList<GmPreset>? _presets;
    private IReadOnlyList<string>? _names;
    private HashSet<string>? _nameSet;
    private SoundFont? _soundFont;
    private bool _loadTried;

    /// <summary>作成する（ファイルはまだ読まない）。</summary>
    /// <param name="path">.sf2 ファイルのパス</param>
    public SoundFontBank(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        FilePath = path;
    }

    /// <summary>.sf2 ファイルのパス</summary>
    public string FilePath { get; }

    /// <summary>最後に起きた読み込みの失敗（無ければ null）</summary>
    public string? LastError { get; private set; }

    /// <summary>使える音色（楽器を番号順、続いてドラムキットを番号順）。読めなければ空。</summary>
    public IReadOnlyList<GmPreset> Presets
    {
        get
        {
            EnsureHeaders();
            return _presets!;
        }
    }

    /// <summary>使える音色名（<see cref="Presets"/> と同じ順）。</summary>
    public IReadOnlyList<string> PresetNames
    {
        get
        {
            EnsureHeaders();
            return _names!;
        }
    }

    /// <summary>音色が1つ以上あり、使えるか。</summary>
    public bool IsAvailable => Presets.Count > 0;

    /// <summary>この音源にある音色名か。</summary>
    public bool Contains(string? presetName)
    {
        EnsureHeaders();
        return presetName is not null && _nameSet!.Contains(presetName);
    }

    /// <summary>音の波形まで読み込んだ SoundFont（2回目以降は同じもの）。読めなければ null（理由は <see cref="LastError"/>）。</summary>
    public SoundFont? GetSoundFont()
    {
        lock (_lock)
        {
            if (!_loadTried)
            {
                _loadTried = true;
                try
                {
                    _soundFont = new SoundFont(FilePath);
                }
                catch (Exception ex) when (IsReadError(ex))
                {
                    LastError = ex.Message;
                }
            }

            return _soundFont;
        }
    }

    /// <summary>
    /// SoundFont の音色の見出し（phdr）だけを読む。波形（sdta）は読み飛ばす。
    /// </summary>
    /// <exception cref="InvalidDataException">SoundFont の形式でない、または見出しが無い</exception>
    public static IReadOnlyList<SoundFontPresetHeader> ReadPresetHeaders(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
        try
        {
            if (ReadId(reader) != "RIFF")
            {
                throw new InvalidDataException("SoundFont（RIFF）の形式ではありません。");
            }

            long riffSize = reader.ReadUInt32();
            long riffEnd = Math.Min(stream.Length, stream.Position + riffSize);
            if (ReadId(reader) != "sfbk")
            {
                throw new InvalidDataException("SoundFont（sfbk）の形式ではありません。");
            }

            while (stream.Position + 8 <= riffEnd)
            {
                string id = ReadId(reader);
                long size = reader.ReadUInt32();
                long next = stream.Position + size + (size & 1);
                if (id == "LIST" && size >= 4 && ReadId(reader) == "pdta")
                {
                    return ReadPhdr(reader, Math.Min(stream.Position - 4 + size, riffEnd));
                }

                stream.Position = next;
            }
        }
        catch (EndOfStreamException ex)
        {
            throw new InvalidDataException("SoundFont のファイルが途中で切れています。", ex);
        }

        throw new InvalidDataException("SoundFont に音色の一覧（pdta）がありません。");
    }

    private static IReadOnlyList<SoundFontPresetHeader> ReadPhdr(BinaryReader reader, long listEnd)
    {
        Stream stream = reader.BaseStream;
        while (stream.Position + 8 <= listEnd)
        {
            string id = ReadId(reader);
            long size = reader.ReadUInt32();
            if (id != "phdr")
            {
                stream.Position += size + (size & 1);
                continue;
            }

            // 最後の1件（EOP）は終わりの印なので読まない
            int count = (int)(size / PresetHeaderSize) - 1;
            var headers = new List<SoundFontPresetHeader>(Math.Max(0, count));
            for (int i = 0; i < count; i++)
            {
                byte[] record = reader.ReadBytes(PresetHeaderSize);
                if (record.Length < PresetHeaderSize)
                {
                    throw new EndOfStreamException();
                }

                string name = Encoding.ASCII.GetString(record, 0, 20);
                int end = name.IndexOf('\0', StringComparison.Ordinal);
                headers.Add(new SoundFontPresetHeader(
                    BitConverter.ToUInt16(record, 22), BitConverter.ToUInt16(record, 20), (end < 0 ? name : name[..end]).Trim()));
            }

            return headers;
        }

        throw new InvalidDataException("SoundFont に音色の見出し（phdr）がありません。");
    }

    private static string ReadId(BinaryReader reader)
    {
        byte[] id = reader.ReadBytes(4);
        if (id.Length < 4)
        {
            throw new EndOfStreamException();
        }

        return Encoding.ASCII.GetString(id);
    }

    internal static bool IsReadError(Exception ex) =>
        ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException or ArgumentException;

    private void EnsureHeaders()
    {
        lock (_lock)
        {
            if (_presets is not null)
            {
                return;
            }

            var presets = new List<GmPreset>();
            try
            {
                using FileStream stream = File.OpenRead(FilePath);
                foreach (SoundFontPresetHeader header in ReadPresetHeaders(stream))
                {
                    if (header.Program <= 127 && (header.Bank == 0 || header.Bank == DrumBank))
                    {
                        presets.Add(new GmPreset(header.Bank == DrumBank, header.Program));
                    }
                }
            }
            catch (Exception ex) when (IsReadError(ex))
            {
                LastError = ex.Message;
                presets.Clear();
            }

            _presets = presets.Distinct().OrderBy(p => p.IsDrumKit).ThenBy(p => p.Number).ToArray();
            _names = _presets.Select(p => p.Name).ToArray();
            _nameSet = new HashSet<string>(_names, StringComparer.Ordinal);
        }
    }
}
