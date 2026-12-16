using System.Text.Json.Serialization;

namespace MusicSoftware.Sequencer.Model;

/// <summary>トラックの種類。</summary>
public enum TrackKind
{
    /// <summary>ノート（MIDI）を楽器で鳴らすトラック</summary>
    Midi,

    /// <summary>音声ファイル（クリップ）をそのまま鳴らすトラック</summary>
    Audio,
}

/// <summary>
/// 音声トラックに置いた音声ファイル1つ（クリップ）。音声は初期ではテンポを変えても伸び縮みしない。
/// 置く位置はティックで持つので、テンポを変えると小節に対する位置は保たれ、終わりの位置（ティック）が変わる。
/// 「曲のテンポに合わせる」（<see cref="FollowTempo"/>、Issue #166）をオンにすると、元のテンポ（<see cref="SourceTempo"/>）から
/// 曲のテンポへ伸び縮みさせて鳴らす（長さは拍で決まり、曲のテンポを変えても同じ小節・拍に収まる）。
/// ファイルのうち使う範囲（<see cref="OffsetSeconds"/> から <see cref="DurationSeconds"/> 秒）だけを鳴らし、
/// ファイルそのものは書き換えない。編集の対象を参照で区別するためクラスにしている。
/// </summary>
public sealed class AudioClipRegion
{
    /// <summary>クリップの音量の下限（dB）</summary>
    public const double MinGainDb = -40;

    /// <summary>クリップの音量の上限（dB）</summary>
    public const double MaxGainDb = 12;

    /// <summary>元のテンポの下限（BPM。曲のテンポと同じ範囲）</summary>
    public const double MinSourceTempo = SequencerProject.MinTempo;

    /// <summary>元のテンポの上限（BPM）</summary>
    public const double MaxSourceTempo = SequencerProject.MaxTempo;

    /// <summary>空のクリップを作る（JSON 読み込み用）。</summary>
    public AudioClipRegion()
    {
    }

    /// <summary>値を指定して作る。</summary>
    /// <param name="filePath">音声ファイルの場所（絶対パス）</param>
    /// <param name="startTick">置く位置（ティック）</param>
    /// <param name="durationSeconds">使う長さ（秒）</param>
    /// <param name="name">表示名（null ならファイル名）</param>
    public AudioClipRegion(string filePath, long startTick, double durationSeconds, string? name = null)
    {
        FilePath = filePath;
        StartTick = startTick;
        DurationSeconds = durationSeconds;
        Name = name ?? Path.GetFileNameWithoutExtension(filePath);
    }

    /// <summary>音声ファイルの場所（絶対パス。ファイルはコピーせず、そのまま参照する）</summary>
    public string FilePath { get; set; } = "";

    /// <summary>
    /// 曲ファイル（.msproj）のフォルダから見た音声ファイルの場所（区切りは「/」）。保存のときに求め直す。
    /// 別の PC・Mac へ曲ファイルを移したとき、絶対パスで見つからなければこれで探す（<see cref="AudioTracks.ClipFileLocator"/>）。
    /// 未保存・別のドライブなど、相対で表せないときは null
    /// </summary>
    public string? RelativePath { get; set; }

    /// <summary>表示名</summary>
    public string Name { get; set; } = "";

    /// <summary>置く位置（ティック、0以上）</summary>
    public long StartTick { get; set; }

    /// <summary>
    /// 使う長さ（秒）。読み込んだときに、ファイルの長さから <see cref="OffsetSeconds"/> を引いた長さを超えないように直す
    /// （0 は「まだ分からない」で、ファイルの残り全部にする）
    /// </summary>
    public double DurationSeconds { get; set; }

    /// <summary>ファイルの頭から何秒の位置から使うか（0以上。クリップの左端を縮めると増える）</summary>
    public double OffsetSeconds { get; set; }

    /// <summary>フェードインの長さ（秒、0以上。0 ならフェードしない）</summary>
    public double FadeInSeconds { get; set; }

    /// <summary>フェードアウトの長さ（秒、0以上。0 ならフェードしない）</summary>
    public double FadeOutSeconds { get; set; }

    /// <summary>クリップの音量（dB、<see cref="MinGainDb"/>～<see cref="MaxGainDb"/>。0 で元の音量）</summary>
    public double GainDb { get; set; }

    /// <summary>
    /// 元のテンポ（BPM、<see cref="MinSourceTempo"/>～<see cref="MaxSourceTempo"/>。分からなければ null）。
    /// 素材ブラウザの BPM・自動のテンポ検出・メニューで決める（Issue #166）
    /// </summary>
    public double? SourceTempo { get; set; }

    /// <summary>曲のテンポに合わせて伸び縮みさせるか（元のテンポが分かるときだけ効く。Issue #166）</summary>
    public bool FollowTempo { get; set; }

    /// <summary>曲のテンポに合わせて鳴らすか（<see cref="FollowTempo"/> がオンで元のテンポが分かる）</summary>
    [JsonIgnore]
    public bool IsTempoSynced => FollowTempo && SourceTempo is not null;

    /// <summary>今の値（元に戻す操作で使う。保存しない）</summary>
    [JsonIgnore]
    public AudioClipState State
    {
        get => new(StartTick, OffsetSeconds, DurationSeconds, FadeInSeconds, FadeOutSeconds, GainDb);
        set
        {
            StartTick = value.StartTick;
            OffsetSeconds = value.OffsetSeconds;
            DurationSeconds = value.DurationSeconds;
            FadeInSeconds = value.FadeInSeconds;
            FadeOutSeconds = value.FadeOutSeconds;
            GainDb = value.GainDb;
        }
    }

    /// <summary>dB を倍率にする（0 dB で 1）。</summary>
    public static double DbToLinear(double db) => Math.Pow(10, db / 20);

    /// <summary>複製する。</summary>
    public AudioClipRegion Clone() => new(FilePath, StartTick, DurationSeconds, Name)
    {
        State = State,
        RelativePath = RelativePath,
        SourceTempo = SourceTempo,
        FollowTempo = FollowTempo,
    };

    /// <summary>元のテンポを範囲に収めて小数 2 桁に丸める（数でなければ null）。</summary>
    public static double? CleanTempo(double? bpm) =>
        bpm is double value && double.IsFinite(value) && value > 0
            ? Math.Round(Math.Clamp(value, MinSourceTempo, MaxSourceTempo), 2)
            : null;

    /// <summary>
    /// 読み込んだ値を直す。数でない・負の値は 0、音量は範囲に収め、フェードは長さに収める（長さが 0＝分からないときはフェードを直さない）。
    /// 元のテンポは範囲に収め（数でなければ null）、元のテンポがなければ「合わせる」を外す。
    /// </summary>
    public void Normalize()
    {
        DurationSeconds = NonNegative(DurationSeconds);
        OffsetSeconds = NonNegative(OffsetSeconds);
        FadeInSeconds = NonNegative(FadeInSeconds);
        FadeOutSeconds = NonNegative(FadeOutSeconds);
        GainDb = double.IsFinite(GainDb) ? Math.Clamp(GainDb, MinGainDb, MaxGainDb) : 0;
        SourceTempo = CleanTempo(SourceTempo);
        FollowTempo = FollowTempo && SourceTempo is not null;
        if (DurationSeconds > 0)
        {
            ClampFades();
        }
    }

    /// <summary>
    /// ファイルの長さ（秒）に合わせる。使い始めがファイルの外なら頭に戻し、
    /// 長さが 0（分からない）またはファイルの残りより長ければ残り全部にする。フェードは長さに収める。
    /// </summary>
    /// <param name="sourceSeconds">ファイルの長さ（秒）</param>
    public void FitToSource(double sourceSeconds)
    {
        double source = NonNegative(sourceSeconds);
        if (OffsetSeconds >= source)
        {
            OffsetSeconds = 0;
        }

        double available = source - OffsetSeconds;
        if (DurationSeconds <= 0 || DurationSeconds > available)
        {
            DurationSeconds = available;
        }

        ClampFades();
    }

    /// <summary>フェードを長さに収める（フェードインを先に、フェードアウトは残りに収める）。</summary>
    public void ClampFades()
    {
        FadeInSeconds = Math.Clamp(FadeInSeconds, 0, DurationSeconds);
        FadeOutSeconds = Math.Clamp(FadeOutSeconds, 0, DurationSeconds - FadeInSeconds);
    }

    private static double NonNegative(double value) => double.IsFinite(value) && value > 0 ? value : 0;
}

/// <summary>クリップの位置・使う範囲・フェード・音量（元に戻す操作で前後の値を持つ）。</summary>
/// <param name="StartTick">置く位置（ティック）</param>
/// <param name="OffsetSeconds">ファイルの使い始め（秒）</param>
/// <param name="DurationSeconds">使う長さ（秒）</param>
/// <param name="FadeInSeconds">フェードイン（秒）</param>
/// <param name="FadeOutSeconds">フェードアウト（秒）</param>
/// <param name="GainDb">音量（dB）</param>
public readonly record struct AudioClipState(long StartTick, double OffsetSeconds, double DurationSeconds, double FadeInSeconds, double FadeOutSeconds, double GainDb);
