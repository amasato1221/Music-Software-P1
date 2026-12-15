using System.Text.Json;
using MusicSoftware.Core.Logging;
using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.IO;

namespace MusicSoftware.Sampler.Kits;

/// <summary>キットの保存結果</summary>
public enum KitSaveResult
{
    /// <summary>保存した</summary>
    Saved,

    /// <summary>名前が正しくない</summary>
    InvalidName,

    /// <summary>書き込みに失敗した</summary>
    Failed,
}

/// <summary>
/// キットの保管場所。キット1つを1フォルダ（kit.json と pad01.wav～pad16.wav）として保存する。
/// シーケンサー用の音色名（「サンプラー: 名前 (パッド)」「サンプラー: 名前 (鍵盤)」）もここで扱う。
/// </summary>
public sealed class KitRepository : IKitSource
{
    /// <summary>設定ファイルの名前</summary>
    public const string KitFileName = "kit.json";

    /// <summary>名前の長さの上限</summary>
    public const int MaxNameLength = 50;

    /// <summary>音色名の頭につける文字</summary>
    public const string PresetPrefix = "サンプラー: ";

    /// <summary>パッドの鳴らし方を表す音色名の後ろ</summary>
    public const string PadsSuffix = " (パッド)";

    /// <summary>鍵盤の鳴らし方を表す音色名の後ろ</summary>
    public const string KeyboardSuffix = " (鍵盤)";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _root;
    private readonly IAppLogger _logger;
    private readonly object _cacheLock = new();
    private readonly Dictionary<string, (DateTime Stamp, SamplerKit Kit)> _cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>作成する。</summary>
    /// <param name="root">保存先のフォルダ（なければ保存時に作る）</param>
    /// <param name="logger">ログ</param>
    public KitRepository(string root, IAppLogger logger)
    {
        _root = root ?? throw new ArgumentNullException(nameof(root));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>保存先のフォルダ</summary>
    public string Root => _root;

    /// <inheritdoc />
    public IReadOnlyList<string> PresetNames =>
        ListKits().SelectMany(k => new[] { ToPresetName(k, SamplerPlayStyle.Pads), ToPresetName(k, SamplerPlayStyle.Keyboard) }).ToArray();

    /// <summary>キットの名前として使えるか（空、長すぎ、ファイル名に使えない文字、「.」「..」は不可）。</summary>
    public static bool IsValidName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        string trimmed = name.Trim();
        return trimmed.Length <= MaxNameLength
            && trimmed != "." && trimmed != ".."
            && trimmed.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            && trimmed.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) < 0;
    }

    /// <summary>キット名と鳴らし方から音色名を作る。</summary>
    public static string ToPresetName(string kitName, SamplerPlayStyle style) =>
        PresetPrefix + kitName + (style == SamplerPlayStyle.Keyboard ? KeyboardSuffix : PadsSuffix);

    /// <summary>音色名をキット名と鳴らし方に分ける。サンプラーの音色名でなければ false。</summary>
    public static bool TryParsePresetName(string? presetName, out string kitName, out SamplerPlayStyle style)
    {
        kitName = string.Empty;
        style = SamplerPlayStyle.Pads;
        if (presetName is null || !presetName.StartsWith(PresetPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        string rest = presetName[PresetPrefix.Length..];
        if (rest.EndsWith(PadsSuffix, StringComparison.Ordinal))
        {
            kitName = rest[..^PadsSuffix.Length];
        }
        else if (rest.EndsWith(KeyboardSuffix, StringComparison.Ordinal))
        {
            kitName = rest[..^KeyboardSuffix.Length];
            style = SamplerPlayStyle.Keyboard;
        }
        else
        {
            return false;
        }

        return kitName.Length > 0;
    }

    /// <summary>保存したキットの名前の一覧（名前順）。</summary>
    public IReadOnlyList<string> ListKits()
    {
        try
        {
            if (!Directory.Exists(_root))
            {
                return Array.Empty<string>();
            }

            return Directory.GetDirectories(_root)
                .Where(d => File.Exists(Path.Combine(d, KitFileName)))
                .Select(Path.GetFileName)
                .OfType<string>()
                .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn("サンプラーのキット一覧を読めませんでした", ex);
            return Array.Empty<string>();
        }
    }

    /// <summary>キットがあるか。</summary>
    public bool Exists(string name) => IsValidName(name) && File.Exists(Path.Combine(_root, name.Trim(), KitFileName));

    /// <summary>キットを保存する（同じ名前は上書き）。</summary>
    public KitSaveResult Save(string name, SamplerKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        if (!IsValidName(name))
        {
            return KitSaveResult.InvalidName;
        }

        string dir = Path.Combine(_root, name.Trim());
        try
        {
            Directory.CreateDirectory(dir);
            var file = new KitFile
            {
                Style = kit.Style.ToString(),
                KeyboardPad = kit.KeyboardPad,
            };

            for (int i = 0; i < SamplerEngine.PadCount; i++)
            {
                KitPad pad = i < kit.Pads.Count ? kit.Pads[i] : KitPad.Empty;
                string wav = Path.Combine(dir, PadFileName(i));
                if (pad.Buffer is null)
                {
                    // 空にしたパッドの古い音は消す
                    File.Delete(wav);
                    continue;
                }

                SampleIo.WriteWav(pad.Buffer, wav);
                file.Pads.Add(PadFile.From(i, PadFileName(i), pad.Settings.Normalize()));
            }

            File.WriteAllText(Path.Combine(dir, KitFileName), JsonSerializer.Serialize(file, JsonOptions));
            lock (_cacheLock)
            {
                _cache.Remove(name.Trim());
            }

            return KitSaveResult.Saved;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Error($"サンプラーのキット「{name}」を保存できませんでした", ex);
            return KitSaveResult.Failed;
        }
    }

    /// <summary>キットを読み込む。ない・壊れている場合は null。読めない音のパッドは空にする。</summary>
    public SamplerKit? Load(string name)
    {
        if (!Exists(name))
        {
            return null;
        }

        string dir = Path.Combine(_root, name.Trim());
        string jsonPath = Path.Combine(dir, KitFileName);
        try
        {
            DateTime stamp = File.GetLastWriteTimeUtc(jsonPath);
            lock (_cacheLock)
            {
                if (_cache.TryGetValue(name.Trim(), out var cached) && cached.Stamp == stamp)
                {
                    return cached.Kit;
                }
            }

            KitFile? file = JsonSerializer.Deserialize<KitFile>(File.ReadAllText(jsonPath));
            if (file is null)
            {
                return null;
            }

            var pads = Enumerable.Repeat(KitPad.Empty, SamplerEngine.PadCount).ToArray();
            foreach (PadFile pad in file.Pads ?? new List<PadFile>())
            {
                if (pad.Index < 0 || pad.Index >= SamplerEngine.PadCount || string.IsNullOrEmpty(pad.SampleFile))
                {
                    continue;
                }

                pads[pad.Index] = LoadPad(dir, pad);
            }

            SamplerPlayStyle style = Enum.TryParse(file.Style, out SamplerPlayStyle s) ? s : SamplerPlayStyle.Pads;
            var kit = new SamplerKit(pads, style, Math.Clamp(file.KeyboardPad, 0, SamplerEngine.PadCount - 1));
            lock (_cacheLock)
            {
                _cache[name.Trim()] = (stamp, kit);
            }

            return kit;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.Error($"サンプラーのキット「{name}」を読み込めませんでした", ex);
            return null;
        }
    }

    /// <summary>キットを削除する。消せたら true。</summary>
    public bool Delete(string name)
    {
        if (!Exists(name))
        {
            return false;
        }

        try
        {
            Directory.Delete(Path.Combine(_root, name.Trim()), recursive: true);
            lock (_cacheLock)
            {
                _cache.Remove(name.Trim());
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Error($"サンプラーのキット「{name}」を削除できませんでした", ex);
            return false;
        }
    }

    /// <inheritdoc />
    public KitSounds? Find(string presetName)
    {
        if (!TryParsePresetName(presetName, out string kitName, out SamplerPlayStyle style))
        {
            return null;
        }

        SamplerKit? kit = Load(kitName);
        return kit is null ? null : (kit with { Style = style }).ToSounds();
    }

    /// <summary>パッドの音のファイル名（pad01.wav～pad16.wav）</summary>
    internal static string PadFileName(int index) => $"pad{index + 1:00}.wav";

    private KitPad LoadPad(string dir, PadFile pad)
    {
        string path = Path.Combine(dir, Path.GetFileName(pad.SampleFile!));
        try
        {
            SampleBuffer buffer = new WavSampleDecoder().Decode(path);
            return new KitPad(buffer, pad.ToSettings());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or InvalidDataException)
        {
            _logger.Warn($"サンプラーの音「{path}」を読めませんでした（空のパッドにします）", ex);
            return KitPad.Empty;
        }
    }

    /// <summary>kit.json の中身</summary>
    internal sealed class KitFile
    {
        public int Version { get; set; } = 1;

        public string Style { get; set; } = nameof(SamplerPlayStyle.Pads);

        public int KeyboardPad { get; set; }

        public List<PadFile> Pads { get; set; } = new();
    }

    /// <summary>kit.json のパッド1つ分</summary>
    internal sealed class PadFile
    {
        public int Index { get; set; }

        public string? SampleFile { get; set; }

        public string Name { get; set; } = string.Empty;

        public double Start { get; set; }

        public double End { get; set; } = 1;

        public double LoopStart { get; set; }

        public double LoopEnd { get; set; } = 1;

        public bool Loop { get; set; }

        public int RootNote { get; set; } = PadSound.DefaultRootNote;

        public float Volume { get; set; } = PadSettings.Default.Volume;

        public bool Gate { get; set; }

        public double AttackMs { get; set; }

        public double ReleaseMs { get; set; } = PadSettings.Default.ReleaseMs;

        // 以下は Issue #188 で追加。無い（古い）キットは既定値（中央・ずれなし・組なし・順再生）になる
        public float Pan { get; set; }

        public int Tune { get; set; }

        public int FineTune { get; set; }

        public int ChokeGroup { get; set; }

        public bool Reverse { get; set; }

        public static PadFile From(int index, string sampleFile, PadSettings s) => new()
        {
            Index = index,
            SampleFile = sampleFile,
            Name = s.Name,
            Start = s.Region.Start,
            End = s.Region.End,
            LoopStart = s.Region.LoopStart,
            LoopEnd = s.Region.LoopEnd,
            Loop = s.Region.LoopEnabled,
            RootNote = s.RootNote,
            Volume = s.Volume,
            Gate = s.Gate,
            AttackMs = s.AttackMs,
            ReleaseMs = s.ReleaseMs,
            Pan = s.Pan,
            Tune = s.Tune,
            FineTune = s.FineTune,
            ChokeGroup = s.ChokeGroup,
            Reverse = s.Reverse,
        };

        public PadSettings ToSettings() => new PadSettings(
            Name ?? string.Empty,
            new SampleRegion(Start, End, LoopStart, LoopEnd, Loop),
            RootNote,
            Volume,
            Gate,
            AttackMs,
            ReleaseMs)
        {
            Pan = Pan,
            Tune = Tune,
            FineTune = FineTune,
            ChokeGroup = ChokeGroup,
            Reverse = Reverse,
        }.Normalize();
    }
}
