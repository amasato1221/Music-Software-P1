using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Sequencer.Automation;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Engine;

/// <summary>
/// シーケンスの再生エンジン（ISampleProvider）。サンプル単位で時刻を進め、
/// ノートの開始・終了を各トラックの ISynthesizer に送り、楽器の音とメトロノームを混ぜて返す。
/// 止まっている間も楽器の音（試し弾き・余韻）は出し続ける。
/// 操作（再生・停止・移動・データの差し替え）は UI スレッドから、Read は音声スレッドから呼ばれるため、ロックで守る。
/// </summary>
public sealed class SequencePlayer : ISampleProvider
{
    /// <summary>自動で止まるまでの、最後のノートの後の余白（ティック、2拍）</summary>
    public const long EndMarginTicks = 960;

    /// <summary>オートメーションがあるとき、値を計算し直す間隔の最大（フレーム）。音量・パンは間を直線で補う</summary>
    public const int AutomationBlockFrames = 128;

    private readonly object _lock = new();
    private readonly TransportClock _clock;
    private readonly MetronomeClick _click;
    private float[] _temp = new float[4096];
    private PlaybackSnapshot _snapshot = PlaybackSnapshot.Empty;
    private double _position;
    private long _publishedTick;
    private int _eventIndex;
    private double _nextBeatTick;
    private long _countInEnd;
    private volatile bool _playing;

    /// <summary>作成する（ステレオ・float、サンプリング周波数は clock に合わせる）。</summary>
    public SequencePlayer(TransportClock clock)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _click = new MetronomeClick(clock.SampleRate);
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(clock.SampleRate, 2);
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat { get; }

    /// <summary>再生中か</summary>
    public bool IsPlaying => _playing;

    /// <summary>現在の再生位置（ティック）。どのスレッドからでも読める</summary>
    public long PositionTick => Interlocked.Read(ref _publishedTick);

    /// <summary>メトロノームを鳴らすか</summary>
    public bool MetronomeEnabled { get; set; }

    /// <summary>メトロノームの音量（0～1）</summary>
    public float MetronomeVolume
    {
        get => _click.Volume;
        set => _click.Volume = Math.Clamp(value, 0f, 1f);
    }

    /// <summary>
    /// 音量・パン以外のオートメーションの値を渡す先（トラック番号、パラメーターの ID、0～1 の値）。
    /// 再生中に音声スレッドから呼ぶため、渡す先は軽く・ロックを長く持たない処理にすること。ミキサーがつなぐ。
    /// </summary>
    public Action<int, string, double>? ParameterSink { get; set; }

    /// <summary>最後のノートを過ぎたら自動で止めるか（録音中は false にする）</summary>
    public bool StopAtEnd { get; set; } = true;

    /// <summary>現在のソングデータ</summary>
    public PlaybackSnapshot Snapshot
    {
        get
        {
            lock (_lock)
            {
                return _snapshot;
            }
        }
    }

    /// <summary>ソングデータを差し替える。外れたトラックや鳴らなくなったトラックの音は止める。</summary>
    public void SetSnapshot(PlaybackSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        lock (_lock)
        {
            foreach (PlaybackTrack old in _snapshot.Tracks)
            {
                PlaybackTrack? now = snapshot.Tracks.FirstOrDefault(t => ReferenceEquals(t.Synth, old.Synth));
                if (now is null || (old.Audible && !now.Audible))
                {
                    old.Synth.AllNotesOff();
                }
            }

            _snapshot = snapshot;
            _eventIndex = snapshot.FindFirstIndex(_position);
        }
    }

    /// <summary>再生を始める。</summary>
    /// <param name="fromTick">開始位置</param>
    /// <param name="countInTicks">カウントイン（この長さだけ手前からメトロノームを鳴らす）</param>
    public void Start(long fromTick, long countInTicks = 0)
    {
        lock (_lock)
        {
            long start = Math.Max(0, fromTick);
            _countInEnd = start;
            MoveTo(start - Math.Max(0, countInTicks));
            _playing = true;
        }
    }

    /// <summary>止める（鳴っている音もすべて止める）。位置はそのまま。</summary>
    public void Stop()
    {
        lock (_lock)
        {
            _playing = false;
            _click.Reset();
            AllNotesOff();
        }
    }

    /// <summary>再生位置を移動する。再生中なら鳴っている音を止めてから移動する。</summary>
    public void Seek(long tick)
    {
        lock (_lock)
        {
            if (_playing)
            {
                AllNotesOff();
            }

            _countInEnd = 0;
            MoveTo(Math.Max(0, tick));
        }
    }

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        buffer.Clear();
        int frames = buffer.Length / 2;
        lock (_lock)
        {
            int done = 0;
            while (done < frames)
            {
                int chunk = frames - done;
                if (_playing)
                {
                    chunk = Math.Min(chunk, Advance());
                    if (_playing && _snapshot.HasAutomation)
                    {
                        chunk = Math.Min(chunk, AutomationBlockFrames);
                    }
                }

                Render(buffer.Slice(done * 2, chunk * 2));
                if (_playing)
                {
                    _position += chunk * _clock.TicksPerSample;
                }

                done += chunk;
            }

            Interlocked.Exchange(ref _publishedTick, (long)Math.Floor(_position));
        }

        return buffer.Length;
    }

    /// <summary>
    /// 現在位置までのイベントを送り、ループ・自動停止・メトロノームを処理する。
    /// 戻り値は次の出来事までのフレーム数（1以上）。
    /// </summary>
    private int Advance()
    {
        PlaybackSnapshot s = _snapshot;

        // ループの終わりに来たら、鳴っている音をすべて止めてから始めに戻る
        if (s.LoopActive && _position >= s.LoopEnd)
        {
            AllNotesOff();
            MoveTo(s.LoopStart);
        }

        while (_eventIndex < s.Events.Count && s.Events[_eventIndex].Tick <= _position)
        {
            ScheduledEvent ev = s.Events[_eventIndex++];
            PlaybackTrack track = s.Tracks[ev.Track];
            if (!ev.IsOn)
            {
                track.Synth.NoteOff(ev.Note);
            }
            else if (track.Audible)
            {
                track.Synth.NoteOn(ev.Note, ev.Velocity);
            }
        }

        if (_position >= _nextBeatTick)
        {
            long beat = TransportClock.FloorDiv((long)Math.Round(_nextBeatTick), _clock.TicksPerBeat);
            if (MetronomeEnabled || _nextBeatTick < _countInEnd)
            {
                _click.Trigger(beat % _clock.Numerator == 0);
            }

            _nextBeatTick += _clock.TicksPerBeat;
        }

        // 最後のノートを過ぎたら止める（ループ中・カウントイン中は止めない）
        if (StopAtEnd && !s.LoopActive && _position >= _countInEnd && _position >= s.EndTick + EndMarginTicks)
        {
            _playing = false;
            _click.Reset();
            return int.MaxValue;
        }

        double next = _nextBeatTick;
        if (_eventIndex < s.Events.Count)
        {
            next = Math.Min(next, s.Events[_eventIndex].Tick);
        }

        if (s.LoopActive)
        {
            next = Math.Min(next, s.LoopEnd);
        }

        double frames = Math.Ceiling((next - _position) / _clock.TicksPerSample);
        return (int)Math.Clamp(frames, 1, int.MaxValue);
    }

    /// <summary>各トラックの楽器の音とメトロノームを混ぜる。</summary>
    private void Render(Span<float> output)
    {
        if (_temp.Length < output.Length)
        {
            _temp = new float[output.Length];
        }

        Span<float> temp = _temp.AsSpan(0, output.Length);
        int frames = output.Length / 2;
        double startTick = _position;
        double endTick = _position + (frames * _clock.TicksPerSample);
        for (int t = 0; t < _snapshot.Tracks.Count; t++)
        {
            PlaybackTrack track = _snapshot.Tracks[t];
            temp.Clear();
            int read = track.Synth.Read(temp);

            // 再生中はオートメーションの値を使う。区間の始めと終わりの値の間を直線でつなぎ、音のぷつぷつを防ぐ
            bool automate = _playing && track.HasAutomation;
            (float left0, float right0) = Gains(LaneValue(track.VolumeLane, startTick, automate, track.Volume), LaneValue(track.PanLane, startTick, automate, track.Pan));
            (float left1, float right1) = Gains(LaneValue(track.VolumeLane, endTick, automate, track.Volume), LaneValue(track.PanLane, endTick, automate, track.Pan));
            int readFrames = read / 2;
            for (int f = 0; f < readFrames; f++)
            {
                float k = frames > 1 ? (float)f / frames : 0f;
                output[f * 2] += temp[f * 2] * (left0 + ((left1 - left0) * k));
                output[(f * 2) + 1] += temp[(f * 2) + 1] * (right0 + ((right1 - right0) * k));
            }

            if (automate && ParameterSink is { } sink)
            {
                foreach (PlaybackLane lane in track.OtherLanes)
                {
                    sink(t, lane.ParameterId, AutomationCurve.ValueAt(lane.Points, startTick)!.Value);
                }
            }
        }

        _click.MixInto(output);
    }

    /// <summary>音量とパンから左右の音量を求める（パンは中央で左右とも等倍、端で片側0）。</summary>
    internal static (float Left, float Right) Gains(float volume, float pan) =>
        (volume * Math.Min(1f, 2f * (1f - pan)), volume * Math.Min(1f, 2f * pan));

    /// <summary>オートメーションを使うならその位置の値、使わない（レーンがない・止まっている）ならつまみの値。</summary>
    internal static float LaneValue(AutomationPoint[]? lane, double tick, bool automate, float knob) =>
        automate && lane is not null ? (float)AutomationCurve.ValueAt(lane, tick)!.Value : knob;

    private void MoveTo(double tick)
    {
        _position = tick;
        _eventIndex = _snapshot.FindFirstIndex(tick);
        long beatTicks = _clock.TicksPerBeat;
        _nextBeatTick = Math.Ceiling(tick / beatTicks) * beatTicks;
        Interlocked.Exchange(ref _publishedTick, (long)Math.Floor(tick));
    }

    private void AllNotesOff()
    {
        foreach (PlaybackTrack track in _snapshot.Tracks)
        {
            track.Synth.AllNotesOff();
        }
    }
}
