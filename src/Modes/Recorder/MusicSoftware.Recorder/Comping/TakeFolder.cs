using System.Globalization;
using System.Text.Json;
using MusicSoftware.Recorder.Platform;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Recorder.Comping;

/// <summary>テイク1つの情報。</summary>
public sealed class TakeInfo
{
    /// <summary>テイク番号（1 から）</summary>
    public int Index { get; set; }

    /// <summary>フォルダ内のファイル名（例 take_01.wav）</summary>
    public string FileName { get; set; } = "";

    /// <summary>長さ（フレーム）</summary>
    public long Frames { get; set; }
}

/// <summary>
/// テイクフォルダ（ループ録音1回分）。フォルダに take_NN.wav と takes.json を置く。
/// 使わなかったテイクも消さずに残す。
/// </summary>
public sealed class TakeFolder
{
    /// <summary>選択情報のファイル名</summary>
    public const string InfoFileName = "takes.json";

    /// <summary>形式の版（読み込みの互換用）</summary>
    public int Version { get; set; } = 1;

    /// <summary>サンプリング周波数</summary>
    public int SampleRate { get; set; }

    /// <summary>チャンネル数</summary>
    public int Channels { get; set; }

    /// <summary>ビット数</summary>
    public int BitDepth { get; set; }

    /// <summary>ループ1周の長さ（フレーム）＝完成版の長さ</summary>
    public long LoopFrames { get; set; }

    /// <summary>テンポ</summary>
    public int Bpm { get; set; }

    /// <summary>1小節の拍数</summary>
    public int BeatsPerBar { get; set; }

    /// <summary>小節数</summary>
    public int Bars { get; set; }

    /// <summary>クロスフェード（ミリ秒）</summary>
    public int CrossfadeMs { get; set; } = CompRenderer.DefaultCrossfadeMs;

    /// <summary>テイク</summary>
    public List<TakeInfo> Takes { get; set; } = new();

    /// <summary>完成版の区間</summary>
    public List<CompSegment> Comp { get; set; } = new();

    /// <summary>テイクのファイル名（2桁の連番）</summary>
    public static string TakeFileName(int index) => string.Create(CultureInfo.InvariantCulture, $"take_{index:00}.wav");

    /// <summary>1拍のフレーム数</summary>
    public long BeatFrames => Bpm <= 0 || BeatsPerBar <= 0 || Bars <= 0 ? 0 : LoopFrames / (BeatsPerBar * (long)Bars);
}

/// <summary>テイクフォルダの一覧（画面表示用）。</summary>
public sealed record TakeFolderEntry(string Path, string Name, int TakeCount, DateTime Modified);

/// <summary>テイクフォルダの作成・保存・読み込み・一覧。</summary>
public sealed class TakeFolderStore
{
    /// <summary>録音フォルダの中に作るテイク用フォルダの名前</summary>
    public const string RootFolderName = "テイク";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly IRecorderFileSystem _files;
    private readonly Func<string, IEnumerable<string>> _enumerateDirectories;

    /// <summary>作成する。</summary>
    /// <param name="files">ファイル操作</param>
    /// <param name="enumerateDirectories">フォルダ内のフォルダ一覧（既定は Directory.EnumerateDirectories）</param>
    public TakeFolderStore(IRecorderFileSystem files, Func<string, IEnumerable<string>>? enumerateDirectories = null)
    {
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _enumerateDirectories = enumerateDirectories ?? Directory.EnumerateDirectories;
    }

    /// <summary>録音フォルダからテイク用フォルダのパスを作る。</summary>
    public static string RootOf(string recordingFolder) => Path.Combine(recordingFolder, RootFolderName);

    /// <summary>新しいテイクフォルダを作る（「テイク_日時」、同名があれば _2, _3…）。</summary>
    public string CreateNew(string root, DateTime now)
    {
        string baseName = "テイク_" + now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        string path = Path.Combine(root, baseName);
        for (int n = 2; _files.DirectoryExists(path); n++)
        {
            path = Path.Combine(root, $"{baseName}_{n}");
        }

        _files.CreateDirectory(path);
        return path;
    }

    /// <summary>選択情報を保存する。</summary>
    public void Save(string folder, TakeFolder info)
    {
        ArgumentNullException.ThrowIfNull(info);
        _files.WriteAllText(Path.Combine(folder, TakeFolder.InfoFileName), JsonSerializer.Serialize(info, JsonOptions));
    }

    /// <summary>選択情報を読む。読めない・中身がおかしいときは例外（TakeFolderException）。</summary>
    public TakeFolder Load(string folder)
    {
        string path = Path.Combine(folder, TakeFolder.InfoFileName);
        TakeFolder? info;
        try
        {
            info = JsonSerializer.Deserialize<TakeFolder>(_files.ReadAllText(path), JsonOptions);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new TakeFolderException(FailureExplainer.Compose("テイクフォルダを読み込めませんでした。", ex));
        }

        if (info is null || info.SampleRate <= 0 || info.Channels is < 1 or > 2 || info.LoopFrames <= 0 || info.Takes.Count == 0)
        {
            throw new TakeFolderException("テイクフォルダの情報が正しくありません。");
        }

        return info;
    }

    /// <summary>テイクフォルダの一覧（新しい順）。takes.json があるフォルダだけ。</summary>
    public IReadOnlyList<TakeFolderEntry> List(string root)
    {
        if (!_files.DirectoryExists(root))
        {
            return Array.Empty<TakeFolderEntry>();
        }

        var result = new List<TakeFolderEntry>();
        foreach (string dir in _enumerateDirectories(root))
        {
            string infoPath = Path.Combine(dir, TakeFolder.InfoFileName);
            if (!_files.FileExists(infoPath))
            {
                continue;
            }

            int count = _files.EnumerateFiles(dir, "take_*.wav").Count();
            result.Add(new TakeFolderEntry(dir, Path.GetFileName(dir), count, _files.GetLastWriteTime(infoPath)));
        }

        return result.OrderByDescending(e => e.Modified).ThenBy(e => e.Name, StringComparer.Ordinal).ToList();
    }
}

/// <summary>テイクフォルダを扱えないときの例外（利用者に見せる文）。</summary>
public sealed class TakeFolderException(string message) : Exception(message);
