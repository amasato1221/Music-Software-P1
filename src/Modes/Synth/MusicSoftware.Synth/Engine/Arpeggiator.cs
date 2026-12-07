namespace MusicSoftware.Synth.Engine;

/// <summary>アルペジエーターが鳴らす先（エンジン）。</summary>
internal interface IArpTarget
{
    /// <summary>音を鳴らす。</summary>
    void ArpNoteOn(int note);

    /// <summary>音を止める。</summary>
    void ArpNoteOff(int note);
}

/// <summary>
/// アルペジエーター。押さえている鍵盤を、テンポに合わせて1音ずつ順に鳴らす。
/// 音声スレッドだけが触る。
/// </summary>
internal sealed class Arpeggiator
{
    private readonly List<int> _held = new(32);
    private readonly Random _random;
    private int _index = -1;
    private bool _ascending = true;
    private double _samplesToNext;
    private double _gateRemaining;
    private int _sounding = -1;

    /// <summary>作成する。</summary>
    /// <param name="seed">ランダムの種</param>
    public Arpeggiator(int seed = 1234)
    {
        _random = new Random(seed);
    }

    /// <summary>押さえている鍵盤（低い順）</summary>
    public IReadOnlyList<int> HeldNotes => _held;

    /// <summary>今鳴らしている音（なければ -1）</summary>
    public int SoundingNote => _sounding;

    /// <summary>鍵盤が押された。</summary>
    public void NoteOn(int note)
    {
        int pos = _held.BinarySearch(note);
        if (pos < 0)
        {
            _held.Insert(~pos, note);
        }
    }

    /// <summary>鍵盤が離された。</summary>
    public void NoteOff(int note) => _held.Remove(note);

    /// <summary>すべての鍵盤を離し、鳴っている音を止める。</summary>
    public void Clear(IArpTarget target)
    {
        _held.Clear();
        StopSounding(target);
        _index = -1;
        _ascending = true;
        _samplesToNext = 0;
    }

    /// <summary>1サンプル進める。音を鳴らす・止める時刻になったら target を呼ぶ。</summary>
    public void Process(SynthPatch patch, int sampleRate, IArpTarget target)
    {
        if (_gateRemaining > 0)
        {
            _gateRemaining--;
            if (_gateRemaining <= 0)
            {
                StopSounding(target);
            }
        }

        if (_held.Count == 0)
        {
            // 鍵盤が離されたら最初からやり直す
            StopSounding(target);
            _index = -1;
            _ascending = true;
            _samplesToNext = 0;
            return;
        }

        _samplesToNext--;
        if (_samplesToNext > 0)
        {
            return;
        }

        double stepSamples = sampleRate * 60.0 / (patch.ArpTempo * patch.ArpStepsPerBeat);
        _samplesToNext += stepSamples;
        StopSounding(target);
        int note = NextNote(patch);
        target.ArpNoteOn(note);
        _sounding = note;
        _gateRemaining = Math.Max(1, stepSamples * patch.ArpGate);
    }

    /// <summary>次に鳴らす音を決める。</summary>
    internal int NextNote(SynthPatch patch)
    {
        int count = _held.Count * patch.ArpOctaves;
        switch (patch.ArpMode)
        {
            case ArpMode.Up:
                _index = (_index + 1) % count;
                break;
            case ArpMode.Down:
                _index = _index <= 0 || _index >= count ? count - 1 : _index - 1;
                break;
            case ArpMode.UpDown:
                _index = NextUpDown(count);
                break;
            default:
                _index = _random.Next(count);
                break;
        }

        int note = _held[_index % _held.Count] + 12 * (_index / _held.Count);
        return Math.Min(note, 127);
    }

    private int NextUpDown(int count)
    {
        if (count == 1)
        {
            return 0;
        }

        if (_index >= count)
        {
            // 鍵盤が減って範囲外になった
            _index = count - 1;
        }

        if (_ascending && _index + 1 >= count)
        {
            _ascending = false;
        }
        else if (!_ascending && _index - 1 < 0)
        {
            _ascending = true;
        }

        return _ascending ? _index + 1 : _index - 1;
    }

    private void StopSounding(IArpTarget target)
    {
        if (_sounding >= 0)
        {
            target.ArpNoteOff(_sounding);
            _sounding = -1;
        }

        _gateRemaining = 0;
    }
}
