using MusicSoftware.Audio.Abstractions;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Drums;

/// <summary>
/// ドラムの音源（ワンショット）。NoteOn で音を最後まで鳴らし、NoteOff では止めない。
/// 出力は 48kHz・ステレオ・float。NoteOn などは別スレッドから呼ばれるため、ロックで守る。
/// </summary>
public sealed class DrumPlayer : ISynthesizer
{
    /// <summary>同時に鳴らせる数</summary>
    public const int MaxVoices = 32;

    private readonly DrumLibrary _library;
    private readonly object _lock = new();
    private readonly List<Voice> _voices = new();
    private Func<int, DrumSample?> _map = _ => null;
    private string _presetName = string.Empty;
    private float _volume = 1f;
    private bool _disposed;

    /// <summary>作成する。</summary>
    /// <param name="library">音の置き場所</param>
    /// <param name="presetName">音色名（null・ドラム以外なら既定のキット）</param>
    public DrumPlayer(DrumLibrary library, string? presetName = null)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(DrumSample.SampleRate, DrumSample.Channels);
        LoadPreset(DrumLibrary.IsDrumPreset(presetName) ? presetName! : DrumLibrary.DefaultKitPreset);
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> PresetNames => _library.PresetNames;

    /// <inheritdoc />
    public string PresetName
    {
        get
        {
            lock (_lock)
            {
                return _presetName;
            }
        }
    }

    /// <summary>鳴っている数（確認用）</summary>
    internal int ActiveVoices
    {
        get
        {
            lock (_lock)
            {
                return _voices.Count;
            }
        }
    }

    /// <inheritdoc />
    public void NoteOn(int note, float velocity)
    {
        Func<int, DrumSample?> map;
        lock (_lock)
        {
            map = _map;
        }

        // ファイルの読み込みはロックの外で行う（初回だけ時間がかかる）
        DrumSample? sample = map(note);
        if (sample is null || sample.Frames == 0 || velocity <= 0)
        {
            return;
        }

        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            // 閉じたハイハットは、開いたハイハットの響きを止める
            if (DrumMap.HiHatClosingNotes.Contains(note))
            {
                _voices.RemoveAll(v => v.Note == DrumMap.OpenHiHatNote);
            }

            if (_voices.Count >= MaxVoices)
            {
                _voices.RemoveAt(0);
            }

            _voices.Add(new Voice(sample, note, Math.Clamp(velocity, 0f, 1f)));
        }
    }

    /// <inheritdoc />
    public void NoteOff(int note)
    {
        // ワンショットのため何もしない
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
        // ドラムは高さを変えない
    }

    /// <inheritdoc />
    public void SetControl(int controller, float value)
    {
        if (controller == 7)
        {
            lock (_lock)
            {
                _volume = float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 1f;
            }
        }
    }

    /// <inheritdoc />
    public void LoadPreset(string presetName)
    {
        Func<int, DrumSample?>? map = _library.Resolve(presetName);
        lock (_lock)
        {
            if (map is null)
            {
                return;
            }

            _map = map;
            _presetName = presetName;
            _voices.Clear();
        }
    }

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        buffer.Clear();
        lock (_lock)
        {
            if (_disposed)
            {
                return buffer.Length;
            }

            int frames = buffer.Length / DrumSample.Channels;
            for (int v = _voices.Count - 1; v >= 0; v--)
            {
                Voice voice = _voices[v];
                float gain = voice.Gain * _volume;
                float[] data = voice.Sample.Data;
                int n = Math.Min(frames, voice.Sample.Frames - voice.Position);
                int src = voice.Position * DrumSample.Channels;
                for (int i = 0; i < n * DrumSample.Channels; i++)
                {
                    buffer[i] += data[src + i] * gain;
                }

                voice.Position += n;
                if (voice.Position >= voice.Sample.Frames)
                {
                    _voices.RemoveAt(v);
                }
            }
        }

        return buffer.Length;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            _voices.Clear();
        }
    }

    /// <summary>鳴っている音1つ</summary>
    private sealed class Voice(DrumSample sample, int note, float gain)
    {
        public DrumSample Sample { get; } = sample;

        public int Note { get; } = note;

        public float Gain { get; } = gain;

        public int Position { get; set; }
    }
}
