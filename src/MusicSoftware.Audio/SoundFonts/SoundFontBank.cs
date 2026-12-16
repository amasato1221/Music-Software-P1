using System.Text;
using MeltySynth;

namespace MusicSoftware.Audio.SoundFonts;

/// <summary>SoundFont の中の音色の見出し（音の波形は読まない）。</summary>
/// <param name="Bank">バンク番号（0=楽器、128=ドラムキット）</param>
/// <param name="Program">音色番号</param>
/// <param name="Name">ファイル内の音色名（英語）</param>
public sealed record SoundFontPresetHeader(int Bank, int Program, string Name);

/// <summary>
/// SoundFont（.sf2）1つ。音色の一覧は見出しだけを読んで作り（軽い）、音の波形は1回だけ読み込んで共有する。
/// 波形（約32MB）の読み込みは <see cref="LoadAsync"/> で裏のスレッドで行う。音を作る処理を止めないよう、
/// 楽器は <see cref="TryGetSoundFont"/>（待たない）で読み込み済みかを確かめて使う。
/// 一覧に出すのは GM の楽器（バンク0）とドラムキット（バンク128）だけ。スレッド安全。
/// </summary>
public sealed class SoundFontBank
{
    /// <summary>ドラムキットのバンク番号</summary>
    public const int DrumBank = 128;

    /// <summary>読み込み中にステータスバーへ出す文</summary>
    public const string LoadingMessage = "生楽器の音源を読み込み中…";

    /// <summary>読み込みが終わったときにステータスバーへ出す文</summary>
    public const string LoadedMessage = "生楽器の音源を読み込みました";

    private const int PresetHeaderSize = 38;

    private readonly object _lock = new();
    private readonly object _loadGate = new();
    private readonly Func<string, SoundFont> _loader;
    private Task<SoundFont?>? _loadTask;
    private bool _loadDone;
    private IReadOnlyList<GmPreset>? _presets;
    private IReadOnlyList<string>? _names;
    private HashSet<string>? _nameSet;
    private SoundFont? _soundFont;

    /// <summary>作成する（ファイルはまだ読まない）。</summary>
    /// <param name="path">.sf2 ファイルのパス</param>
    public SoundFontBank(string path)
        : this(path, static p => new SoundFont(p))
    {
    }

    /// <summary>作成する（テスト用。波形を読む処理を差し替える）。</summary>
    /// <param name="path">.sf2 ファイルのパス</param>
    /// <param name="loader">パスから波形まで読み込む処理</param>
    internal SoundFontBank(string path, Func<string, SoundFont> loader)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(loader);
        FilePath = path;
        _loader = loader;
    }

    /// <summary>波形の読み込みを始めたとき（1回だけ。始めたスレッドで呼ぶ）。</summary>
    public event EventHandler? LoadStarted;

    /// <summary>波形の読み込みが終わったとき（成功・失敗とも1回だけ。読み込んだ裏のスレッドで呼ぶ）。</summary>
    public event EventHandler? LoadFinished;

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

    /// <summary>波形の読み込みが終わり、使える状態か。</summary>
    public bool IsLoaded => Volatile.Read(ref _loadDone) && _soundFont is not null;

    /// <summary>波形を読み込み中か（始めていて、まだ終わっていない）。</summary>
    public bool IsLoading
    {
        get
        {
            lock (_loadGate)
            {
                return _loadTask is not null && !Volatile.Read(ref _loadDone);
            }
        }
    }

    /// <summary>この音源にある音色名か。</summary>
    public bool Contains(string? presetName)
    {
        EnsureHeaders();
        return presetName is not null && _nameSet!.Contains(presetName);
    }

    /// <summary>
    /// 音の波形まで読み込んだ SoundFont（2回目以降は同じもの）。読み込みが終わるまで待つ。
    /// 読めなければ null（理由は <see cref="LastError"/>）。音を作る処理の中では使わず <see cref="TryGetSoundFont"/> を使う。
    /// </summary>
    public SoundFont? GetSoundFont() => LoadAsync().GetAwaiter().GetResult();

    /// <summary>
    /// 読み込みが終わっていれば SoundFont を返す（読めなかったときも null）。待たない・読み込みも始めない。
    /// </summary>
    public SoundFont? TryGetSoundFont() => Volatile.Read(ref _loadDone) ? _soundFont : null;

    /// <summary>
    /// 波形の読み込みを裏のスレッドで始める（すでに始めていれば同じ処理を返す。何度呼んでも読むのは1回）。
    /// </summary>
    /// <returns>読み込んだ SoundFont（読めなければ null）を返す処理</returns>
    public Task<SoundFont?> LoadAsync()
    {
        Task<SoundFont?> task;
        lock (_loadGate)
        {
            if (_loadTask is not null)
            {
                return _loadTask;
            }

            task = new Task<SoundFont?>(Load);
            _loadTask = task;
        }

        // 「読み込み中」を先に知らせてから始める（終わりの知らせが先に来ないように）
        try
        {
            LoadStarted?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            task.Start(TaskScheduler.Default);
        }

        return task;
    }

    /// <summary>
    /// 読み込みの始まりと終わりを、ステータスバーに出す文で知らせるようにする。
    /// 始まりは <see cref="LoadingMessage"/>、終わりは <see cref="LoadedMessage"/> か読めなかった理由。
    /// </summary>
    /// <param name="report">文を受け取る処理（別スレッドから呼ばれる。画面へは UI スレッドに移して出すこと）</param>
    public void ReportLoadingTo(Action<string> report)
    {
        ArgumentNullException.ThrowIfNull(report);
        LoadStarted += (_, _) => report(LoadingMessage);
        LoadFinished += (_, _) => report(LoadResultMessage());
    }

    /// <summary>読み込みが終わったときの文（読めたか、読めなかった理由）。</summary>
    internal string LoadResultMessage() =>
        IsLoaded ? LoadedMessage : $"生楽器の音源を読み込めませんでした: {LastError ?? "原因不明"}";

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

    private SoundFont? Load()
    {
        try
        {
            _soundFont = _loader(FilePath);
        }
        catch (Exception ex) when (IsReadError(ex))
        {
            LastError = ex.Message;
        }
        finally
        {
            Volatile.Write(ref _loadDone, true);
        }

        LoadFinished?.Invoke(this, EventArgs.Empty);
        return _soundFont;
    }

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
