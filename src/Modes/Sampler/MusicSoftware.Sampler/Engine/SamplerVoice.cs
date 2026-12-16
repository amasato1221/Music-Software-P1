namespace MusicSoftware.Sampler.Engine;

/// <summary>
/// 1つの発音。切り出し範囲の中を、音の高さに応じた速さで読み進める（線形補間）。
/// 音声スレッドだけが使う（エンジンのロックの中で呼ばれる）。
/// </summary>
internal sealed class SamplerVoice
{
    /// <summary>止めるときの短い余韻（ミリ秒）。プツッという音を防ぐ。</summary>
    public const double QuickReleaseMs = 5;

    private readonly PadSound _sound;
    private readonly double _step;
    private readonly int _endFrame;
    private readonly int _loopStart;
    private readonly int _loopEnd;
    private readonly bool _loop;
    private readonly float _gain;
    private readonly float _leftGain;
    private readonly float _rightGain;
    private readonly bool _reverse;
    private readonly int _frames;
    private readonly double _attackStep;
    private double _position;
    private double _level;
    private double _releaseStep;

    /// <summary>作成する。</summary>
    /// <param name="sound">鳴らす音</param>
    /// <param name="note">押されたノート番号（NoteOff の照合用）</param>
    /// <param name="semitones">元の高さから何半音ずらすか</param>
    /// <param name="velocity">強さ（0～1）</param>
    /// <param name="age">発音の順番（古いものから止めるため）</param>
    public SamplerVoice(PadSound sound, int note, double semitones, float velocity, long age)
    {
        _sound = sound;
        Note = note;
        Age = age;
        int frames = sound.Buffer.FrameCount;
        _frames = frames;
        _reverse = sound.Reverse;
        SampleRegion region = sound.Region.Normalize();
        if (_reverse)
        {
            // 逆再生は、音を後ろから読む。範囲も後ろから数えた位置に置き換える
            region = new SampleRegion(1 - region.End, 1 - region.Start, 1 - region.LoopEnd, 1 - region.LoopStart, region.LoopEnabled);
        }

        int start = SampleRegion.ToFrame(region.Start, frames);
        _endFrame = SampleRegion.ToFrame(region.End, frames);
        _loopStart = SampleRegion.ToFrame(region.LoopStart, frames);
        _loopEnd = SampleRegion.ToFrame(region.LoopEnd, frames);
        _loop = region.LoopEnabled && _loopEnd > _loopStart;
        _position = start;
        _step = Math.Pow(2, semitones / 12.0);
        _gain = Math.Clamp(sound.Volume, 0f, 1f) * Math.Clamp(velocity, 0f, 1f);

        // パッドのパン（サンプラー全体のパンと同じ決まり：中央で左右とも 1、端で反対側が 0）
        float pan = float.IsFinite(sound.Pan) ? (Math.Clamp(sound.Pan, -1f, 1f) + 1f) / 2f : 0.5f;
        _leftGain = Math.Min(1f, 2f * (1f - pan));
        _rightGain = Math.Min(1f, 2f * pan);
        ChokeGroup = sound.ChokeGroup;

        double attackFrames = Math.Clamp(sound.AttackMs, 0, PadSound.MaxEnvelopeMs) * SampleBuffer.SampleRate / 1000.0;
        if (attackFrames < 1)
        {
            _level = 1;
            _attackStep = 0;
        }
        else
        {
            _level = 0;
            _attackStep = 1.0 / attackFrames;
        }

        IsFinished = _endFrame <= start;
    }

    /// <summary>ノート番号</summary>
    public int Note { get; }

    /// <summary>同時に鳴らさない組（0＝組なし）</summary>
    public int ChokeGroup { get; }

    /// <summary>発音の順番</summary>
    public long Age { get; }

    /// <summary>余韻に入ったか</summary>
    public bool IsReleasing { get; private set; }

    /// <summary>サステインペダルで止めるのを待っているか</summary>
    public bool IsSustained { get; set; }

    /// <summary>鳴り終わったか</summary>
    public bool IsFinished { get; private set; }

    /// <summary>離したときに止める音か（Gate かループ中）</summary>
    public bool StopsOnRelease => _sound.StopsOnRelease;

    /// <summary>余韻に入る。</summary>
    /// <param name="quick">true なら短い余韻ですぐ止める</param>
    public void Release(bool quick)
    {
        double ms = quick ? QuickReleaseMs : Math.Clamp(_sound.ReleaseMs, 0, PadSound.MaxEnvelopeMs);
        double frames = Math.Max(1, ms * SampleBuffer.SampleRate / 1000.0);
        double step = Math.Max(_level, 1e-6) / frames;

        // すでに余韻中なら、より速い方を使う
        if (!IsReleasing || step > _releaseStep)
        {
            _releaseStep = step;
        }

        IsReleasing = true;
    }

    /// <summary>出力へ足し込む（左右交互）。</summary>
    /// <param name="buffer">出力</param>
    /// <param name="bendSemitones">ピッチベンド（半音）</param>
    public void Render(Span<float> buffer, double bendSemitones)
    {
        double step = bendSemitones == 0 ? _step : _step * Math.Pow(2, bendSemitones / 12.0);
        SampleBuffer data = _sound.Buffer;
        int frames = buffer.Length / 2;
        for (int f = 0; f < frames && !IsFinished; f++)
        {
            int i = (int)_position;
            double frac = _position - i;
            float left = Interpolate(data, i, frac, 0);
            float right = Interpolate(data, i, frac, 1);
            float g = (float)(_gain * _level);
            buffer[f * 2] += left * g * _leftGain;
            buffer[f * 2 + 1] += right * g * _rightGain;

            AdvanceEnvelope();
            _position += step;
            if (_loop && _position >= _loopEnd)
            {
                _position = _loopStart + (_position - _loopEnd) % (_loopEnd - _loopStart);
            }
            else if (!_loop && _position >= _endFrame)
            {
                IsFinished = true;
            }
        }
    }

    private float Interpolate(SampleBuffer data, int index, double frac, int channel)
    {
        float a = Sample(data, index, channel);
        float b = Sample(data, index + 1, channel);
        return (float)(a + (b - a) * frac);
    }

    /// <summary>読む位置の音（逆再生なら後ろから数えた位置。範囲外は 0）</summary>
    private float Sample(SampleBuffer data, int index, int channel) =>
        data.Get(_reverse ? _frames - 1 - index : index, channel);

    private void AdvanceEnvelope()
    {
        if (IsReleasing)
        {
            _level -= _releaseStep;
            if (_level <= 0)
            {
                _level = 0;
                IsFinished = true;
            }
        }
        else if (_level < 1)
        {
            _level = Math.Min(1, _level + _attackStep);
        }
    }
}
