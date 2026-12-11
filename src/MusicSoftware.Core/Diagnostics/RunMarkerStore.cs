using System.Text.Json;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Util;

namespace MusicSoftware.Core.Diagnostics;

/// <summary>
/// 「実行中の印」を読み書きする（Issue #105）。印は起動ごとに別のファイル（running-プロセス番号.json）にし、
/// アプリを2つ同時に開いても、動いている方の印を異常終了と取り違えないようにする。
/// ファイルの読み書きに失敗してもアプリは止めない（ログに残して続ける）。
/// </summary>
public sealed class RunMarkerStore
{
    /// <summary>印のファイル名の頭</summary>
    public const string FilePrefix = "running-";

    /// <summary>印のファイルの拡張子</summary>
    public const string FileExtension = ".json";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _directory;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _time;
    private readonly Func<int, DateTime, bool> _isAlive;
    private readonly IFileOperations _files;
    private RunMarker? _current;

    /// <summary>作成する。</summary>
    /// <param name="directory">印を置くフォルダ（アプリのデータフォルダの中）</param>
    /// <param name="logger">ログ</param>
    /// <param name="time">現在時刻（テスト用に差し替え可能）</param>
    /// <param name="isAlive">プロセス番号と開始時刻から、そのプロセスがまだ動いているかを返す（既定は <see cref="ProcessLiveness.IsAlive"/>）</param>
    public RunMarkerStore(string directory, IAppLogger logger, TimeProvider? time = null, Func<int, DateTime, bool>? isAlive = null)
        : this(directory, logger, time, isAlive, FileOperations.Instance)
    {
    }

    /// <summary>ファイル操作を差し替えて作成する（テスト用）。</summary>
    internal RunMarkerStore(string directory, IAppLogger logger, TimeProvider? time, Func<int, DateTime, bool>? isAlive, IFileOperations files)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new ArgumentException("フォルダが空です。", nameof(directory));
        }

        ArgumentNullException.ThrowIfNull(logger);
        _directory = directory;
        _logger = logger;
        _time = time ?? TimeProvider.System;
        _isAlive = isAlive ?? ProcessLiveness.IsAlive;
        _files = files;
    }

    /// <summary>今の印（<see cref="Begin"/> の前は null）</summary>
    public RunMarker? Current => _current;

    /// <summary>プロセス番号から印のファイルの場所を返す。</summary>
    public string PathFor(int processId) => Path.Combine(_directory, FilePrefix + processId + FileExtension);

    /// <summary>
    /// 起動時に呼ぶ。前の起動で残った印のうち、もう動いていないプロセスのものを集めて消し（＝異常終了）、
    /// この起動の印を書く。
    /// </summary>
    /// <param name="processId">この起動のプロセス番号</param>
    /// <param name="processStartUtc">この起動のプロセスの開始時刻（UTC）</param>
    /// <param name="version">アプリの版</param>
    /// <returns>異常終了した前の起動の印（なければ空）</returns>
    public IReadOnlyList<RunMarker> Begin(int processId, DateTime processStartUtc, string version)
    {
        var abnormal = new List<RunMarker>();
        try
        {
            _files.CreateDirectory(_directory);
            foreach (string file in _files.EnumerateFiles(_directory, FilePrefix + "*" + FileExtension).ToList())
            {
                RunMarker? marker = TryRead(file);

                // 読めた印で、そのプロセスがまだ動いていれば、同時に開いている別のアプリなので触らない
                if (marker is not null && _isAlive(marker.ProcessId, marker.ProcessStartUtc))
                {
                    continue;
                }

                abnormal.Add(marker ?? RunMarker.Unreadable);
                TryDelete(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn("前回の終了の状態を確かめられませんでした", ex);
        }

        DateTime now = _time.GetLocalNow().DateTime;
        _current = new RunMarker
        {
            ProcessId = processId,
            ProcessStartUtc = processStartUtc,
            Version = version,
            StartedLocal = now,
            UpdatedLocal = now,
        };
        Write();
        if (abnormal.Count > 0)
        {
            _logger.Warn($"前回の起動が正常に終了していませんでした（{abnormal.Count}件）");
        }

        return abnormal;
    }

    /// <summary>開いているモードが変わったときに呼ぶ（印に書き残す）。<see cref="Begin"/> の前や同じモードなら何もしない。</summary>
    public void SetMode(string? modeId)
    {
        if (_current is null || _current.LastModeId == modeId)
        {
            return;
        }

        _current = _current with { LastModeId = modeId, UpdatedLocal = _time.GetLocalNow().DateTime };
        Write();
    }

    /// <summary>正常に終了するとき（更新して再起動する直前も）に呼ぶ。印を消す。</summary>
    public void EndCleanly()
    {
        if (_current is null)
        {
            return;
        }

        TryDelete(PathFor(_current.ProcessId));
    }

    /// <summary>
    /// <see cref="EndCleanly"/> のあとで終了できなかったとき（更新の適用に失敗したときなど）に呼ぶ。印を書き直す。
    /// </summary>
    public void Resume()
    {
        if (_current is null)
        {
            return;
        }

        Write();
    }

    private RunMarker? TryRead(string file)
    {
        try
        {
            return JsonSerializer.Deserialize<RunMarker>(_files.ReadAllText(file));
        }
        catch (JsonException ex)
        {
            _logger.Warn("実行中の印が壊れていました", ex);
            return null;
        }
    }

    private void Write()
    {
        string path = PathFor(_current!.ProcessId);
        string temp = path + ".tmp";
        try
        {
            // 書きかけで止まっても壊れた印が残らないよう、別名で書いてから置き換える
            _files.CreateDirectory(_directory);
            _files.WriteAllText(temp, JsonSerializer.Serialize(_current, JsonOptions));
            _files.Move(temp, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn("実行中の印を書けませんでした", ex);
        }
    }

    private void TryDelete(string file)
    {
        try
        {
            _files.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn("実行中の印を消せませんでした", ex);
        }
    }
}
