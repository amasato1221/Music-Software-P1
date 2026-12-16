using System.Diagnostics;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Synth.Input;

/// <summary>
/// 録音ボタンを押していなくても、直近に弾いたフレーズを覚えておく（「いま弾いた演奏を残す」用、Issue #187）。
/// すべての鍵盤を離してから <see cref="GapSeconds"/> 秒以上あけて弾き始めると、新しいフレーズとして前のものを捨てる。
/// 長く弾き続けたときは、最後の音から <see cref="MaxSeconds"/> 秒より前に終わった音を捨てる。
/// 画面・PC キーは UI スレッド、MIDI キーボードは MIDI スレッドから呼ばれるので、中はロックで守る。
/// </summary>
public sealed class PhraseCapture
{
    /// <summary>新しいフレーズとみなす、鍵盤を離していた時間（秒）</summary>
    public const double GapSeconds = 4;

    /// <summary>覚えておく長さの上限（秒、5分）</summary>
    public const double MaxSeconds = 300;

    /// <summary>音符にしたときの最小の長さ（拍、1/64 拍）</summary>
    internal const double MinLengthBeats = 1.0 / 64;

    private readonly object _lock = new();
    private readonly Func<double> _clock;
    private readonly List<Entry> _notes = new();
    private int _held;
    private double _lastRelease = double.NegativeInfinity;

    /// <summary>作成する。</summary>
    /// <param name="clock">今の時刻（秒、増えていくもの）。null なら起動からの経過時間</param>
    public PhraseCapture(Func<double>? clock = null)
    {
        if (clock is null)
        {
            var watch = Stopwatch.StartNew();
            clock = () => watch.Elapsed.TotalSeconds;
        }

        _clock = clock;
    }

    /// <summary>覚えている音の数</summary>
    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _notes.Count;
            }
        }
    }

    /// <summary>覚えている音があるか</summary>
    public bool HasPhrase => Count > 0;

    /// <summary>音を鳴らし始めた。</summary>
    /// <param name="note">ノート番号</param>
    /// <param name="velocity">強さ（0～1）</param>
    public void NoteOn(int note, float velocity)
    {
        lock (_lock)
        {
            double now = _clock();
            if (_held == 0 && now - _lastRelease >= GapSeconds)
            {
                // しばらく弾いていなかった：新しいフレーズ
                _notes.Clear();
            }

            _held++;
            _notes.Add(new Entry(now, note, Math.Clamp(velocity, 0f, 1f)));
            Trim(now);
        }
    }

    /// <summary>音を止めた。鳴らしていない音なら何もしない。</summary>
    /// <param name="note">ノート番号</param>
    public void NoteOff(int note)
    {
        lock (_lock)
        {
            double now = _clock();
            for (int i = _notes.Count - 1; i >= 0; i--)
            {
                Entry e = _notes[i];
                if (e.Note == note && e.End is null)
                {
                    e.End = now;
                    _held--;
                    if (_held == 0)
                    {
                        _lastRelease = now;
                    }

                    return;
                }
            }
        }
    }

    /// <summary>覚えている演奏を捨てる。</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _notes.Clear();
            _held = 0;
            _lastRelease = double.NegativeInfinity;
        }
    }

    /// <summary>
    /// 覚えている演奏を、最初の音を 0 拍目にそろえた音符にする（拍はテンポから計算する）。
    /// 押したままの音は今の時刻で終わったことにする。
    /// </summary>
    /// <param name="tempo">テンポ（BPM、0 より大きい）</param>
    public IReadOnlyList<ImportedNote> ToNotes(double tempo)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tempo);
        lock (_lock)
        {
            if (_notes.Count == 0)
            {
                return Array.Empty<ImportedNote>();
            }

            double now = _clock();
            double first = _notes.Min(e => e.Start);
            double beatsPerSecond = tempo / 60.0;
            return _notes
                .Select(e => new ImportedNote(
                    (e.Start - first) * beatsPerSecond,
                    Math.Max(MinLengthBeats, ((e.End ?? now) - e.Start) * beatsPerSecond),
                    e.Note,
                    Math.Clamp((int)Math.Round(e.Velocity * 127), 1, 127)))
                .OrderBy(n => n.StartBeat)
                .ThenBy(n => n.Note)
                .ToList();
        }
    }

    /// <summary>上限より前に終わった音を捨てる（押したままの音は残す）。</summary>
    private void Trim(double now)
    {
        _notes.RemoveAll(e => e.End is double end && now - end > MaxSeconds);
    }

    private sealed class Entry(double start, int note, float velocity)
    {
        public double Start { get; } = start;

        public int Note { get; } = note;

        public float Velocity { get; } = velocity;

        public double? End { get; set; }
    }
}
