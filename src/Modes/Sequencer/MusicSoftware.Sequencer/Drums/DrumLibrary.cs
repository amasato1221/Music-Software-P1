using MusicSoftware.Core.Logging;

namespace MusicSoftware.Sequencer.Drums;

/// <summary>内蔵キット1つ。</summary>
/// <param name="Name">表示名</param>
/// <param name="Folder">内蔵の音のフォルダ内のフォルダ名</param>
public sealed record DrumKitInfo(string Name, string Folder);

/// <summary>
/// ドラムの音の置き場所。アプリに同梱した内蔵キット（読み取り専用）と、
/// 利用者が取り込んだ WAV（%APPDATA%\MusicSoftwareP1\drums）を音色名で扱う。
/// 音色名は「ドラム: キット名」（GM の並びで全部の音）と「ドラム音: ファイル名」（どのノートでもその音）。
/// </summary>
public sealed class DrumLibrary
{
    /// <summary>内蔵キットの音色名の頭</summary>
    public const string KitPrefix = "ドラム: ";

    /// <summary>取り込んだ音の音色名の頭</summary>
    public const string SoundPrefix = "ドラム音: ";

    /// <summary>取り込める WAV の大きさの上限（バイト）</summary>
    public const long MaxImportBytes = 50L * 1024 * 1024;

    /// <summary>内蔵キット</summary>
    public static IReadOnlyList<DrumKitInfo> Kits { get; } = new DrumKitInfo[]
    {
        new("スタンダード", "standard"),
        new("エレクトロ", "electro"),
    };

    /// <summary>既定のキット（ドラムトラックの音色が未設定のとき）</summary>
    public static string DefaultKitPreset => KitPrefix + Kits[0].Name;

    private readonly string _builtInRoot;
    private readonly string _userRoot;
    private readonly IAppLogger _logger;
    private readonly object _lock = new();
    private readonly Dictionary<string, (DateTime Stamp, DrumSample? Sample)> _cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>作成する。</summary>
    /// <param name="builtInRoot">内蔵キットのフォルダ（アプリと同じ場所の Drums）</param>
    /// <param name="userRoot">取り込んだ音の保存先（なければ取り込み時に作る）</param>
    /// <param name="logger">ログ</param>
    public DrumLibrary(string builtInRoot, string userRoot, IAppLogger logger)
    {
        _builtInRoot = builtInRoot ?? throw new ArgumentNullException(nameof(builtInRoot));
        _userRoot = userRoot ?? throw new ArgumentNullException(nameof(userRoot));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>取り込んだ音の保存先</summary>
    public string UserRoot => _userRoot;

    /// <summary>選べる音色名（内蔵キット、取り込んだ音の順）。</summary>
    public IReadOnlyList<string> PresetNames =>
        Kits.Where(k => Directory.Exists(Path.Combine(_builtInRoot, k.Folder))).Select(k => KitPrefix + k.Name)
            .Concat(ListUserSounds().Select(f => SoundPrefix + f))
            .ToArray();

    /// <summary>ドラムの音色名か（頭の文字だけで判断する）。</summary>
    public static bool IsDrumPreset(string? presetName) =>
        presetName is not null
        && (presetName.StartsWith(KitPrefix, StringComparison.Ordinal) || presetName.StartsWith(SoundPrefix, StringComparison.Ordinal));

    /// <summary>取り込んだ音のファイル名（名前順）。</summary>
    public IReadOnlyList<string> ListUserSounds()
    {
        try
        {
            if (!Directory.Exists(_userRoot))
            {
                return Array.Empty<string>();
            }

            return Directory.GetFiles(_userRoot, "*.wav")
                .Select(Path.GetFileName)
                .OfType<string>()
                .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn("取り込んだドラムの音の一覧を読めませんでした", ex);
            return Array.Empty<string>();
        }
    }

    /// <summary>
    /// 音色名から、ノート番号→音 の対応を作る。ドラムの音色名でない・見つからない場合は null。
    /// 対応にない（音のない）ノートは null を返す。
    /// </summary>
    public Func<int, DrumSample?>? Resolve(string? presetName)
    {
        if (presetName is null)
        {
            return null;
        }

        if (presetName.StartsWith(KitPrefix, StringComparison.Ordinal))
        {
            string name = presetName[KitPrefix.Length..];
            DrumKitInfo? kit = Kits.FirstOrDefault(k => k.Name == name);
            if (kit is null)
            {
                return null;
            }

            string dir = Path.Combine(_builtInRoot, kit.Folder);
            return note => DrumMap.Find(note) is { } sound ? GetSample(Path.Combine(dir, sound.FileName)) : null;
        }

        if (presetName.StartsWith(SoundPrefix, StringComparison.Ordinal))
        {
            string file = Path.GetFileName(presetName[SoundPrefix.Length..]);
            if (file.Length == 0)
            {
                return null;
            }

            string path = Path.Combine(_userRoot, file);
            return _ => GetSample(path);
        }

        return null;
    }

    /// <summary>
    /// WAV ファイルを取り込む（保存先へ写す）。同じ名前で中身が違うファイルがあれば「名前 (2).wav」のように変える。
    /// 取り込めたら音色名、読めない・大きすぎる・写せない場合は null。
    /// </summary>
    public string? Import(string sourcePath, out string? error)
    {
        ArgumentNullException.ThrowIfNull(sourcePath);
        error = null;
        try
        {
            var info = new FileInfo(sourcePath);
            if (!info.Exists)
            {
                error = "ファイルが見つかりません。";
                return null;
            }

            if (info.Length > MaxImportBytes)
            {
                error = "ファイルが大きすぎます（50MB まで）。";
                return null;
            }

            // 読めることを先に確かめる
            DrumSample.Load(sourcePath);

            Directory.CreateDirectory(_userRoot);
            string target = UniqueTarget(sourcePath);
            if (!File.Exists(target))
            {
                File.Copy(sourcePath, target);
            }

            return SoundPrefix + Path.GetFileName(target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or FormatException or ArgumentException or NotSupportedException)
        {
            _logger.Warn($"ドラムの音「{sourcePath}」を取り込めませんでした", ex);
            error = "WAV ファイルとして読めませんでした。";
            return null;
        }
    }

    /// <summary>保存先のファイル名を決める。同じ中身のファイルがあればそれを使う。</summary>
    private string UniqueTarget(string sourcePath)
    {
        string baseName = Path.GetFileNameWithoutExtension(sourcePath);
        for (int i = 1; ; i++)
        {
            string name = i == 1 ? $"{baseName}.wav" : $"{baseName} ({i}).wav";
            string candidate = Path.Combine(_userRoot, name);
            if (!File.Exists(candidate) || SameContent(candidate, sourcePath))
            {
                return candidate;
            }
        }
    }

    private static bool SameContent(string a, string b)
    {
        if (string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var fa = new FileInfo(a);
        var fb = new FileInfo(b);
        return fa.Length == fb.Length && File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));
    }

    /// <summary>音を読み込む（ファイルの更新日時が同じ間は使い回す）。読めなければ null。</summary>
    private DrumSample? GetSample(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            DateTime stamp = File.GetLastWriteTimeUtc(path);
            lock (_lock)
            {
                if (_cache.TryGetValue(path, out var cached) && cached.Stamp == stamp)
                {
                    return cached.Sample;
                }
            }

            DrumSample? sample;
            try
            {
                sample = DrumSample.Load(path);
            }
            catch (Exception ex) when (ex is InvalidDataException or FormatException or ArgumentException or NotSupportedException or EndOfStreamException)
            {
                _logger.Warn($"ドラムの音「{path}」を読めませんでした", ex);
                sample = null;
            }

            lock (_lock)
            {
                _cache[path] = (stamp, sample);
            }

            return sample;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn($"ドラムの音「{path}」を読めませんでした", ex);
            return null;
        }
    }
}
