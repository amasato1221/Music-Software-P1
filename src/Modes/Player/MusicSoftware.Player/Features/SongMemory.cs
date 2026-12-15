using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Settings;
using MusicSoftware.Player.Models;

namespace MusicSoftware.Player.Features;

/// <summary>曲ごとに保存した区間（「イントロ」「ソロ」など）。位置は秒。</summary>
public sealed class SongSection
{
    /// <summary>名前</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>A 地点（秒）</summary>
    public double StartSeconds { get; set; }

    /// <summary>B 地点（秒）</summary>
    public double EndSeconds { get; set; }

    /// <summary>一覧に出す文（"ソロ（1:10～1:32）"）</summary>
    public string DisplayText =>
        $"{Name}（{TimeFormat.Format(TimeSpan.FromSeconds(StartSeconds))}～{TimeFormat.Format(TimeSpan.FromSeconds(EndSeconds))}）";
}

/// <summary>1曲分の記録。</summary>
public sealed class SongRecord
{
    /// <summary>曲のファイルのパス</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>最後に使った日時（UTC）。古い順に消すのに使う。</summary>
    public DateTimeOffset LastUsed { get; set; }

    /// <summary>前回止めた再生位置（秒、0 なら最初から）</summary>
    public double PositionSeconds { get; set; }

    /// <summary>この曲のキー（半音。覚えていなければ null）</summary>
    public int? PitchSemitones { get; set; }

    /// <summary>この曲の速度（倍。覚えていなければ null）</summary>
    public double? Speed { get; set; }

    /// <summary>保存した区間</summary>
    public List<SongSection> Sections { get; set; } = new();
}

/// <summary>保存するときの形（player-songs.json の "songs" 区画）。</summary>
public sealed class SongMemoryData
{
    /// <summary>曲の記録</summary>
    public List<SongRecord> Songs { get; set; } = new();
}

/// <summary>
/// 曲ごとの練習の記録（区間・キー・速度・再生位置）。設定とは別のファイルに保存し、最近使った <see cref="MaxSongs"/> 曲まで残す。
/// 曲はファイルのパスで見分ける（大文字・小文字は区別しない）。
/// </summary>
public sealed class SongMemory
{
    /// <summary>残す曲の数</summary>
    public const int MaxSongs = 500;

    /// <summary>専用のファイルの名前（設定と同じフォルダに置く）</summary>
    public const string FileName = "player-songs.json";

    /// <summary>専用のファイルに保存するときの区画の名前</summary>
    public const string Section = "songs";

    private readonly ISettingsStore _store;
    private readonly TimeProvider _time;
    private readonly string _section;
    private readonly Dictionary<string, SongRecord> _songs = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>作成し、保存した記録を読み込む。</summary>
    /// <param name="store">保存先</param>
    /// <param name="time">時刻（最後に使った日時）</param>
    /// <param name="section">区画の名前</param>
    public SongMemory(ISettingsStore store, TimeProvider time, string section = Section)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        ArgumentException.ThrowIfNullOrWhiteSpace(section);
        _section = section;
        SongMemoryData data = _store.Load<SongMemoryData>(section);
        foreach (SongRecord song in data.Songs ?? new List<SongRecord>())
        {
            if (!string.IsNullOrEmpty(song.Path))
            {
                song.Sections ??= new List<SongSection>();
                _songs[song.Path] = song;
            }
        }
    }

    /// <summary>専用のファイル（フォルダ\player-songs.json）の保存先を作る。</summary>
    public static ISettingsStore OpenFileStore(string folder, IAppLogger logger) =>
        new JsonSettingsStore(System.IO.Path.Combine(folder, FileName), logger);

    /// <summary>記録している曲の数</summary>
    public int Count => _songs.Count;

    /// <summary>曲の記録を探す（なければ null）。</summary>
    public SongRecord? Find(string path) =>
        !string.IsNullOrEmpty(path) && _songs.TryGetValue(path, out SongRecord? song) ? song : null;

    /// <summary>曲の記録を返す（なければ作る）。最後に使った日時を今にする。</summary>
    public SongRecord Touch(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!_songs.TryGetValue(path, out SongRecord? song))
        {
            song = new SongRecord { Path = path };
            _songs[path] = song;
        }

        song.LastUsed = _time.GetUtcNow();
        return song;
    }

    /// <summary>保存する。<see cref="MaxSongs"/> を超えた分は最後に使った日時が古い順に消す。</summary>
    public void Save()
    {
        if (_songs.Count > MaxSongs)
        {
            foreach (SongRecord old in _songs.Values.OrderByDescending(s => s.LastUsed).Skip(MaxSongs).ToList())
            {
                _songs.Remove(old.Path);
            }
        }

        _store.Save(_section, new SongMemoryData { Songs = _songs.Values.OrderBy(s => s.Path, StringComparer.OrdinalIgnoreCase).ToList() });
        _store.Flush();
    }
}

/// <summary>練習の決まり（続きから再生・くり返すたびに速くする）。</summary>
public static class PracticeRules
{
    /// <summary>続きから再生する曲の長さ（これ以上の曲だけ）</summary>
    public static readonly TimeSpan ResumeMinDuration = TimeSpan.FromMinutes(10);

    /// <summary>これより前で止めたときは最初から（ほとんど聴いていない）</summary>
    public static readonly TimeSpan ResumeMinPosition = TimeSpan.FromSeconds(5);

    /// <summary>曲の終わりからこの長さの中で止めたときは最初から（聴き終わっている）</summary>
    public static readonly TimeSpan ResumeEndMargin = TimeSpan.FromSeconds(10);

    /// <summary>くり返すたびに上げる割合の選択肢（%）。速度は 0.05 倍刻みなので 5% 単位。</summary>
    public static readonly IReadOnlyList<int> RampStepChoices = [5, 10];

    /// <summary>速くするときの上限の選択肢（倍）</summary>
    public static readonly IReadOnlyList<double> RampTargetChoices = [0.75, 0.8, 0.9, 1.0, 1.1, 1.25, 1.5];

    /// <summary>
    /// 続きから再生するか。設定がオン、かつ曲が <see cref="ResumeMinDuration"/> 以上、
    /// かつ止めた位置が <see cref="ResumeMinPosition"/> 以上で曲の終わりの <see cref="ResumeEndMargin"/> より前のとき true。
    /// </summary>
    public static bool ShouldResume(bool enabled, TimeSpan saved, TimeSpan duration) =>
        enabled
        && duration >= ResumeMinDuration
        && saved >= ResumeMinPosition
        && saved < duration - ResumeEndMargin;

    /// <summary>
    /// くり返したときの次の速度。今の速度に step% を足し、上限を超えたら上限にする。
    /// 今の速度がすでに上限以上なら今の速度のまま。
    /// </summary>
    public static double NextRampSpeed(double current, int stepPercent, double target)
    {
        if (current >= target)
        {
            return current;
        }

        return Math.Min(target, Math.Round(current + (stepPercent / 100.0), 2));
    }
}
