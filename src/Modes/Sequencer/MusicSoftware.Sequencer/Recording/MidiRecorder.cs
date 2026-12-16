using MusicSoftware.Sequencer.Automation;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Recording;

/// <summary>録音の結果。</summary>
/// <param name="Notes">記録したノート</param>
/// <param name="Controllers">記録したペダル・ピッチベンド・モジュレーション（レーンの ID ごとの点。動かさなかったものは入らない）</param>
/// <param name="StartTick">録り始めの位置</param>
/// <param name="EndTick">止めた位置</param>
public sealed record MidiRecording(IReadOnlyList<NoteEvent> Notes, IReadOnlyDictionary<string, IReadOnlyList<AutomationPoint>> Controllers, long StartTick, long EndTick);

/// <summary>
/// 録音中に受け取ったノートを、再生位置のティックで記録する。
/// MIDI のスレッドと UI スレッドから呼ばれるため、ロックで守る。
/// </summary>
public sealed class MidiRecorder
{
    /// <summary>記録したピッチベンド・モジュレーションの点を間引くときの許容差</summary>
    internal const double ThinTolerance = 0.002;

    private readonly object _lock = new();
    private readonly Dictionary<int, (long Start, int Velocity)> _held = new();
    private readonly List<NoteEvent> _recorded = new();
    private readonly Dictionary<string, List<AutomationPoint>> _controllers = new();
    private bool _recording;
    private long _startTick;

    /// <summary>録音中か</summary>
    public bool IsRecording
    {
        get
        {
            lock (_lock)
            {
                return _recording;
            }
        }
    }

    /// <summary>録音を始める（前の内容は消す）。</summary>
    public void Start() => Start(0);

    /// <summary>録音を始める（前の内容は消す）。startTick は録り始めの位置（ペダルなどのレーンを置き換える範囲の始め）。</summary>
    public void Start(long startTick)
    {
        lock (_lock)
        {
            _held.Clear();
            _recorded.Clear();
            _controllers.Clear();
            _startTick = Math.Max(0, startTick);
            _recording = true;
        }
    }

    /// <summary>
    /// コントロールチェンジを受けた。サステイン（CC64）とモジュレーション（CC1）だけを記録する（Issue #165）。記録したら true。
    /// サステインは 64 以上を「踏む」とし、踏む・離すが変わった位置に段差の点を置く。
    /// </summary>
    public bool Control(int controller, int value, long tick)
    {
        lock (_lock)
        {
            if (!_recording)
            {
                return false;
            }

            long t = Math.Max(0, tick);
            switch (controller)
            {
                case MidiControllerLanes.SustainController:
                    ControllerPoints.AddStep(Lane(MidiControllerLanes.Sustain), t, MidiControllerLanes.FromControl(controller, value), 0);
                    return true;
                case MidiControllerLanes.ModulationController:
                    ControllerPoints.AddPoint(Lane(MidiControllerLanes.Modulation), t, MidiControllerLanes.FromControl(controller, value), 0);
                    return true;
                default:
                    return false;
            }
        }
    }

    /// <summary>ピッチベンド（-8192～8191）を受けた。</summary>
    public void PitchBend(int value14, long tick)
    {
        lock (_lock)
        {
            if (_recording)
            {
                ControllerPoints.AddPoint(Lane(MidiControllerLanes.PitchBend), Math.Max(0, tick), MidiControllerLanes.FromPitchBend(value14), MidiControllerLanes.PitchBendCenter);
            }
        }
    }

    /// <summary>鍵盤が押された。カウントイン中（負の位置）は 0 として記録する。</summary>
    public void NoteOn(int note, int velocity, long tick)
    {
        lock (_lock)
        {
            if (!_recording || note < 0 || note > 127)
            {
                return;
            }

            // 同じ鍵盤が離されないまま押された場合は、前の音をここで終える
            CloseNote(note, tick);
            _held[note] = (Math.Max(0, tick), Math.Clamp(velocity, 1, 127));
        }
    }

    /// <summary>鍵盤が離された。</summary>
    public void NoteOff(int note, long tick)
    {
        lock (_lock)
        {
            if (_recording)
            {
                CloseNote(note, tick);
            }
        }
    }

    /// <summary>録音を終え、記録したノートを返す。押されたままの音はここで終える。</summary>
    public IReadOnlyList<NoteEvent> Stop(long tick) => Finish(tick).Notes;

    /// <summary>
    /// 録音を終え、記録したノートとペダルなどの点を返す。押されたままの音はここで終える。
    /// 踏んだままのペダル・戻していないピッチベンド・モジュレーションは、止めた位置で離す・戻す（その後も鳴り続けないように）。
    /// </summary>
    public MidiRecording Finish(long tick)
    {
        lock (_lock)
        {
            foreach (int note in _held.Keys.ToList())
            {
                CloseNote(note, tick);
            }

            long end = Math.Max(_startTick, tick);
            var controllers = new Dictionary<string, IReadOnlyList<AutomationPoint>>();
            foreach ((string id, List<AutomationPoint> points) in _controllers)
            {
                double rest = id == MidiControllerLanes.PitchBend ? MidiControllerLanes.PitchBendCenter : 0;
                if (points[^1].Value != rest)
                {
                    long at = Math.Max(end, points[^1].Tick);
                    points.Add(new AutomationPoint(at, points[^1].Value));
                    points.Add(new AutomationPoint(at, rest));
                }

                controllers[id] = id == MidiControllerLanes.Sustain ? points.ToList() : AutomationCurve.Thin(points, ThinTolerance);
            }

            var result = new MidiRecording(_recorded.ToList(), controllers, _startTick, end);
            _recording = false;
            _recorded.Clear();
            _controllers.Clear();
            return result;
        }
    }

    private List<AutomationPoint> Lane(string id)
    {
        if (!_controllers.TryGetValue(id, out List<AutomationPoint>? points))
        {
            points = new List<AutomationPoint>();
            _controllers[id] = points;
        }

        return points;
    }

    private void CloseNote(int note, long tick)
    {
        if (_held.Remove(note, out var start))
        {
            long length = Math.Max(1, tick - start.Start);
            _recorded.Add(new NoteEvent(start.Start, length, note, start.Velocity));
        }
    }
}
