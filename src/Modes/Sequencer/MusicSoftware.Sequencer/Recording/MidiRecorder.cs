using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Recording;

/// <summary>
/// 録音中に受け取ったノートを、再生位置のティックで記録する。
/// MIDI のスレッドと UI スレッドから呼ばれるため、ロックで守る。
/// </summary>
public sealed class MidiRecorder
{
    private readonly object _lock = new();
    private readonly Dictionary<int, (long Start, int Velocity)> _held = new();
    private readonly List<NoteEvent> _recorded = new();
    private bool _recording;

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
    public void Start()
    {
        lock (_lock)
        {
            _held.Clear();
            _recorded.Clear();
            _recording = true;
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
    public IReadOnlyList<NoteEvent> Stop(long tick)
    {
        lock (_lock)
        {
            foreach (int note in _held.Keys.ToList())
            {
                CloseNote(note, tick);
            }

            _recording = false;
            var result = _recorded.ToList();
            _recorded.Clear();
            return result;
        }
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
