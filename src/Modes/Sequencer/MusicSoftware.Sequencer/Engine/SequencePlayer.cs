using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Effects;
using MusicSoftware.Audio.Plugins;
using MusicSoftware.Sequencer.Automation;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.Mixing;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Engine;

/// <summary>
/// シーケンスの再生エンジン（ISampleProvider）。サンプル単位で時刻を進め、
/// ノートの開始・終了を各トラックの ISynthesizer に送り、楽器の音とメトロノームを混ぜて返す。
/// 止まっている間も楽器の音（試し弾き・余韻）は出し続ける。
/// トラックの音は <see cref="MixerEngine"/>（インサート・音量・パン・送り・バス・マスター）で混ぜる。
/// 操作（再生・停止・移動・データの差し替え）は UI スレッドから、Read は音声スレッドから呼ばれるため、ロックで守る。
/// </summary>
public sealed class SequencePlayer : ISampleProvider, IMixerAutomationTarget, IDisposable
{
    /// <summary>自動で止まるまでの、最後のノートの後の余白（ティック、2拍）</summary>
    public const long EndMarginTicks = 960;

    /// <summary>オートメーションがあるとき、値を計算し直す間隔の最大（フレーム）。音量・パンは間を直線で補う</summary>
    public const int AutomationBlockFrames = 128;

    private readonly object _lock = new();
    private readonly TransportClock _clock;
    private readonly MetronomeClick _click;
    private MasteringChain? _mastering;
    private readonly MixerEngine _mixer;
    private readonly MixerEngine.ReadTrack _readTrack;
    private float[] _temp = new float[4096];
    private PlaybackSnapshot _snapshot = PlaybackSnapshot.Empty;
    private double _position;
    private long _publishedTick;
    private int _eventIndex;
    private double _nextBeatTick;
    private bool _nextBeatIsDownbeat;
    private long _countInEnd;
    private volatile bool _playing;

    /// <summary>作成する（ステレオ・float、サンプリング周波数は clock に合わせる）。</summary>
    /// <param name="clock">時刻の計算</param>
    /// <param name="createEffect">インサートのエフェクトを作る（null なら内蔵エフェクト）</param>
    /// <param name="vst3Host">インサートの VST3 エフェクトを読み込むホスト（null なら使えない扱い）</param>
    public SequencePlayer(TransportClock clock, Func<string, IEffect?>? createEffect = null, IVst3Host? vst3Host = null)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _click = new MetronomeClick(clock.SampleRate);
        _mixer = new MixerEngine(clock.SampleRate, createEffect, vst3Host);
        _readTrack = ReadTrack;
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

    /// <summary>
    /// マスターの後にかけるマスタリング（再生中の試聴。null ならかけない）。
    /// 画面のスレッドから差し替え、音のスレッドはブロックごとに1回だけ読む。差し替えた古いものは二度と使わない。
    /// メトロノームにはかけない。
    /// </summary>
    public MasteringChain? Mastering
    {
        get => Volatile.Read(ref _mastering);
        set => Volatile.Write(ref _mastering, value);
    }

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
            _mixer.Apply(snapshot.Mixer);
            _eventIndex = snapshot.FindFirstIndex(_position);
        }
    }

    /// <summary>インサートの VST3 エフェクトなどを閉じる（楽器は閉じない。持ち主が閉じる）。</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            _mixer.ReleaseEffects();
        }
    }

    /// <summary>前回読んでからのミキサーのピークを返す（メーター表示用、UI スレッドから呼ぶ）。</summary>
    public MixerMeters TakeMeters()
    {
        lock (_lock)
        {
            return _mixer.TakeMeters();
        }
    }

    /// <summary>インサートのエフェクトを探す（画面でつまみを表示するため）。なければ null。</summary>
    public IEffect? FindInsertEffect(string insertId)
    {
        lock (_lock)
        {
            return _mixer.FindEffect(insertId);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<AutomatableParameter> GetAutomatableParameters(int trackIndex)
    {
        lock (_lock)
        {
            return _mixer.GetAutomatableParameters(trackIndex);
        }
    }

    /// <inheritdoc />
    public bool SetNormalized(int trackIndex, string parameterId, double normalized)
    {
        lock (_lock)
        {
            return _mixer.SetNormalized(trackIndex, parameterId, normalized);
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
                    // 1 つの区切りの中ではテンポは変わらない（Advance がテンポの変化点で区切る）
                    _position += chunk * _clock.TicksPerSampleAt(_position);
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
            if (MetronomeEnabled || _nextBeatTick < _countInEnd)
            {
                _click.Trigger(_nextBeatIsDownbeat);
            }

            // 拍子の変化点（Issue #164）があれば、次の拍はその小節の拍子で数える
            (_nextBeatTick, _nextBeatIsDownbeat) = _clock.Timeline.NextBeat(_nextBeatTick + 1);
        }

        // 最後のノートを過ぎたら止める（ループ中・カウントイン中は止めない）
        if (StopAtEnd && !s.LoopActive && _position >= _countInEnd && _position >= s.EndTick + EndMarginTicks)
        {
            _playing = false;
            _click.Reset();
            return int.MaxValue;
        }

        // テンポの変化点で区切り、区切りの中ではテンポを一定にする
        double next = Math.Min(_nextBeatTick, _clock.TempoMap.NextChangeAfter(_position));
        if (_eventIndex < s.Events.Count)
        {
            next = Math.Min(next, s.Events[_eventIndex].Tick);
        }

        if (s.LoopActive)
        {
            next = Math.Min(next, s.LoopEnd);
        }

        double frames = Math.Ceiling((next - _position) / _clock.TicksPerSampleAt(_position));
        return (int)Math.Clamp(frames, 1, int.MaxValue);
    }

    /// <summary>各トラックの楽器の音をミキサーで混ぜ、メトロノームを足す。</summary>
    private void Render(Span<float> output)
    {
        if (_temp.Length < output.Length)
        {
            _temp = new float[output.Length];
        }

        int frames = output.Length / 2;
        double startTick = _position;
        double endTick = _position + (frames * _clock.TicksPerSampleAt(_position));
        for (int t = 0; t < _snapshot.Tracks.Count; t++)
        {
            // 再生中はオートメーションの値を使う。区間の始めと終わりの値の間を直線でつなぎ、音のぷつぷつを防ぐ
            PlaybackTrack track = _snapshot.Tracks[t];
            if (!_playing || !track.HasAutomation)
            {
                _mixer.ClearGainRamp(t);
                continue;
            }

            (float left0, float right0) = Gains(LaneValue(track.VolumeLane, startTick, true, track.Volume), LaneValue(track.PanLane, startTick, true, track.Pan));
            (float left1, float right1) = Gains(LaneValue(track.VolumeLane, endTick, true, track.Volume), LaneValue(track.PanLane, endTick, true, track.Pan));
            _mixer.SetGainRamp(t, left0, right0, left1, right1);

            // 音量・パン以外（ミキサーの送り・インサートのつまみ）はミキサーに渡す
            foreach (PlaybackLane lane in track.OtherLanes)
            {
                double value = AutomationCurve.ValueAt(lane.Points, startTick)!.Value;
                if (lane.IsMidi)
                {
                    // ペダル・ピッチベンド・モジュレーションは楽器へ直接送る。値が変わったときだけ送る（Issue #165）
                    if (value != lane.LastSent)
                    {
                        MidiControllerLanes.Apply(track.Synth, lane.ParameterId, value);
                        lane.LastSent = value;
                    }

                    continue;
                }

                _mixer.SetNormalized(t, lane.ParameterId, value);
                ParameterSink?.Invoke(t, lane.ParameterId, value);
            }
        }

        _mixer.Render(output, _readTrack, _temp);
        Volatile.Read(ref _mastering)?.Process(output);
        _click.MixInto(output);
    }

    /// <summary>
    /// トラック1つの音を書く。音声クリップのあるトラックは、再生中だけ今の位置のクリップの音を書く
    /// （止まっている間は無音。クリップはテンポで伸び縮みしないので、位置は秒で求める）。
    /// </summary>
    private int ReadTrack(int index, Span<float> buffer)
    {
        PlaybackTrack track = _snapshot.Tracks[index];
        if (track.Clips.Count == 0)
        {
            return track.Synth.Read(buffer);
        }

        buffer.Clear();
        if (_playing)
        {
            double bufferSeconds = (double)(buffer.Length / 2) / _clock.SampleRate;
            Model.TempoMap map = _clock.TempoMap;
            foreach (PlaybackClip clip in track.Clips)
            {
                // テンポの変化点があっても、クリップの頭からの秒数で読む位置を決める
                double offset = map.SecondsBetween(clip.StartTick, _position);
                if (offset < clip.LengthSeconds && offset + bufferSeconds > 0)
                {
                    clip.Data.MixRegion(buffer, offset, _clock.SampleRate, clip.Envelope);
                }
            }
        }

        return buffer.Length;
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
        (_nextBeatTick, _nextBeatIsDownbeat) = _clock.Timeline.NextBeat(tick);
        Interlocked.Exchange(ref _publishedTick, (long)Math.Floor(tick));
    }

    private void AllNotesOff()
    {
        foreach (PlaybackTrack track in _snapshot.Tracks)
        {
            track.Synth.AllNotesOff();
            ResetMidiLanes(track);
        }
    }

    /// <summary>ペダル・ピッチベンドのレーンがあるトラックは、ペダルを離してピッチベンドを戻す（踏んだまま止まらないように）。</summary>
    private static void ResetMidiLanes(PlaybackTrack track)
    {
        bool any = false;
        foreach (PlaybackLane lane in track.OtherLanes)
        {
            if (lane.IsMidi)
            {
                any = true;
                lane.LastSent = double.NaN;
            }
        }

        if (any)
        {
            MidiControllerLanes.Reset(track.Synth);
        }
    }
}
