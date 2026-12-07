using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Music;
using NAudio.Wave;

namespace MusicSoftware.Audio.Synthesis;

/// <summary>
/// 仮の楽器（サイン波、同時発音16）。シンセ完成前にシーケンサーが使う。
/// NoteOn などは別スレッドから呼ばれるため、ロックで保護する。
/// </summary>
public sealed class SineSynthesizer : ISynthesizer
{
    /// <summary>同時発音数</summary>
    public const int MaxVoices = 16;

    /// <summary>プリセット名（1種類のみ）</summary>
    public const string DefaultPreset = "サイン波";

    private const double AttackSeconds = 0.005;
    private const double ReleaseSeconds = 0.15;
    private const float VoiceGain = 0.2f;

    private readonly List<Voice> _voices = new();
    private readonly object _lock = new();
    private bool _sustain;
    private float _pitchBend;
    private float _volume = 1f;
    private float _pan = 0.5f;

    /// <summary>作成する（48kHz・ステレオ）。</summary>
    public SineSynthesizer()
    {
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> PresetNames { get; } = new[] { DefaultPreset };

    /// <inheritdoc />
    public string PresetName => DefaultPreset;

    /// <summary>鳴っている（リリース中を含む）ボイスの数</summary>
    public int ActiveVoiceCount
    {
        get
        {
            lock (_lock)
            {
                return _voices.Count;
            }
        }
    }

    /// <summary>鳴っているノート番号の一覧（確認用）</summary>
    public IReadOnlyList<int> ActiveNotes
    {
        get
        {
            lock (_lock)
            {
                return _voices.Select(v => v.Note).ToList();
            }
        }
    }

    /// <inheritdoc />
    public void NoteOn(int note, float velocity)
    {
        if (!NoteUtil.IsValid(note))
        {
            return;
        }

        lock (_lock)
        {
            Voice? voice = _voices.Find(v => v.Note == note);
            if (voice is null)
            {
                if (_voices.Count >= MaxVoices)
                {
                    // 最も古く鳴り始めたボイスを奪う
                    _voices.RemoveAt(0);
                }

                voice = new Voice(note);
                _voices.Add(voice);
            }

            voice.Velocity = Math.Clamp(velocity, 0f, 1f);
            voice.Releasing = false;
            voice.HeldBySustain = false;
        }
    }

    /// <inheritdoc />
    public void NoteOff(int note)
    {
        lock (_lock)
        {
            foreach (Voice voice in _voices)
            {
                if (voice.Note == note && !voice.Releasing)
                {
                    // サステイン中はペダルを離すまで鳴らし続ける
                    if (_sustain)
                    {
                        voice.HeldBySustain = true;
                    }
                    else
                    {
                        voice.Releasing = true;
                    }
                }
            }
        }
    }

    /// <inheritdoc />
    public void AllNotesOff()
    {
        lock (_lock)
        {
            _voices.Clear();
        }
    }

    /// <inheritdoc />
    public void SetPitchBend(float semitones)
    {
        lock (_lock)
        {
            _pitchBend = semitones;
        }
    }

    /// <inheritdoc />
    public void SetControl(int controller, float value)
    {
        float v = Math.Clamp(value, 0f, 1f);
        lock (_lock)
        {
            switch (controller)
            {
                case 7:
                    _volume = v;
                    break;
                case 10:
                    _pan = v;
                    break;
                case 64:
                    _sustain = v >= 0.5f;
                    if (!_sustain)
                    {
                        foreach (Voice voice in _voices.Where(x => x.HeldBySustain))
                        {
                            voice.HeldBySustain = false;
                            voice.Releasing = true;
                        }
                    }

                    break;
            }
        }
    }

    /// <inheritdoc />
    public void LoadPreset(string presetName)
    {
        // 1種類しかないため何もしない
    }

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        int sampleRate = WaveFormat.SampleRate;
        double attackStep = 1.0 / (AttackSeconds * sampleRate);
        double releaseStep = 1.0 / (ReleaseSeconds * sampleRate);
        int frames = buffer.Length / 2;

        lock (_lock)
        {
            double bendFactor = Math.Pow(2, _pitchBend / 12.0);
            float left = _volume * Math.Min(1f, 2f * (1f - _pan));
            float right = _volume * Math.Min(1f, 2f * _pan);

            for (int frame = 0; frame < frames; frame++)
            {
                double sum = 0;
                for (int i = _voices.Count - 1; i >= 0; i--)
                {
                    Voice voice = _voices[i];
                    if (voice.Releasing)
                    {
                        voice.Envelope -= releaseStep;
                        if (voice.Envelope <= 0)
                        {
                            _voices.RemoveAt(i);
                            continue;
                        }
                    }
                    else if (voice.Envelope < 1)
                    {
                        voice.Envelope = Math.Min(1, voice.Envelope + attackStep);
                    }

                    sum += Math.Sin(voice.Phase) * voice.Envelope * voice.Velocity * VoiceGain;
                    voice.Phase += 2 * Math.PI * voice.Frequency * bendFactor / sampleRate;
                    if (voice.Phase > 2 * Math.PI)
                    {
                        voice.Phase -= 2 * Math.PI;
                    }
                }

                buffer[frame * 2] = (float)sum * left;
                buffer[frame * 2 + 1] = (float)sum * right;
            }
        }

        // 端数（奇数個）は無音で埋める
        for (int i = frames * 2; i < buffer.Length; i++)
        {
            buffer[i] = 0;
        }

        return buffer.Length;
    }

    /// <inheritdoc />
    public void Dispose() => AllNotesOff();

    private sealed class Voice
    {
        public Voice(int note)
        {
            Note = note;
            Frequency = NoteUtil.ToFrequency(note);
        }

        public int Note { get; }

        public double Frequency { get; }

        public float Velocity { get; set; }

        public double Envelope { get; set; }

        public double Phase { get; set; }

        public bool Releasing { get; set; }

        public bool HeldBySustain { get; set; }
    }
}
