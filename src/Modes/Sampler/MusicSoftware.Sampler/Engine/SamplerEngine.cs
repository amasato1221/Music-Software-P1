using MusicSoftware.Audio.Abstractions;
using NAudio.Wave;

namespace MusicSoftware.Sampler.Engine;

/// <summary>鳴らし方</summary>
public enum SamplerPlayStyle
{
    /// <summary>16個のパッド。ノート 36～51 がパッド 1～16 に対応し、元の高さで鳴る</summary>
    Pads,

    /// <summary>鍵盤。選んだパッドの音を、押した鍵盤の高さに変えて鳴らす</summary>
    Keyboard,
}

/// <summary>キット（パッド16個分の音と鳴らし方）。</summary>
/// <param name="Pads">パッドの音（16個。音のないパッドは null）</param>
/// <param name="Style">鳴らし方</param>
/// <param name="KeyboardPad">鍵盤で鳴らすパッドの番号（0～15）</param>
public sealed record KitSounds(IReadOnlyList<PadSound?> Pads, SamplerPlayStyle Style, int KeyboardPad);

/// <summary>キットの取り出し元（保存したキットの一覧）。</summary>
public interface IKitSource
{
    /// <summary>選べる音色名の一覧</summary>
    IReadOnlyList<string> PresetNames { get; }

    /// <summary>音色名からキットを取り出す。見つからない・読めない場合は null。</summary>
    KitSounds? Find(string presetName);
}

/// <summary>
/// サンプラーの音源。<see cref="ISynthesizer"/> として、画面からもシーケンサーからも使える。
/// 出力は 48kHz・ステレオ・float。NoteOn などは別スレッドから呼ばれるため、すべてロックで守る。
/// </summary>
public sealed class SamplerEngine : ISynthesizer
{
    /// <summary>パッドの数</summary>
    public const int PadCount = 16;

    /// <summary>パッド 1 のノート番号（C2。GM のドラムの並びに合わせる）</summary>
    public const int FirstPadNote = 36;

    /// <summary>同時に鳴らせる数</summary>
    public const int MaxVoices = 32;

    private readonly object _lock = new();
    private readonly IKitSource? _kits;
    private readonly PadSound?[] _pads = new PadSound?[PadCount];
    private readonly List<SamplerVoice> _voices = new();
    private long _age;
    private double _pitchBend;
    private float _volume = 1f;
    private float _pan = 0.5f;
    private bool _sustain;
    private SamplerPlayStyle _style = SamplerPlayStyle.Pads;
    private int _keyboardPad;
    private string _presetName = string.Empty;
    private bool _disposed;

    /// <summary>作成する。</summary>
    /// <param name="kits">保存したキットの取り出し元（null なら音色の切替なし）</param>
    public SamplerEngine(IKitSource? kits = null)
    {
        _kits = kits;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(SampleBuffer.SampleRate, SampleBuffer.Channels);
    }

    /// <summary>パッドが鳴らされた（NoteOn で音のあるパッドが鳴ったとき。番号は 0～15）。ロックの外で発生する。</summary>
    public event EventHandler<int>? PadTriggered;

    /// <inheritdoc />
    public WaveFormat WaveFormat { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> PresetNames => _kits?.PresetNames ?? Array.Empty<string>();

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

    /// <summary>鳴らし方</summary>
    public SamplerPlayStyle Style
    {
        get
        {
            lock (_lock)
            {
                return _style;
            }
        }

        set
        {
            lock (_lock)
            {
                _style = value;
            }
        }
    }

    /// <summary>鍵盤で鳴らすパッド（0～15。範囲外は丸める）</summary>
    public int KeyboardPad
    {
        get
        {
            lock (_lock)
            {
                return _keyboardPad;
            }
        }

        set
        {
            lock (_lock)
            {
                _keyboardPad = Math.Clamp(value, 0, PadCount - 1);
            }
        }
    }

    /// <summary>鳴っている数（確認用）</summary>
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

    /// <summary>ノート番号に対応するパッド（パッドの鳴らし方のとき。範囲外は -1）</summary>
    public static int PadOfNote(int note) => note >= FirstPadNote && note < FirstPadNote + PadCount ? note - FirstPadNote : -1;

    /// <summary>パッドのノート番号</summary>
    public static int NoteOfPad(int pad) => FirstPadNote + pad;

    /// <summary>パッドの音を差し替える（null で空にする）。鳴っている音はそのまま最後まで鳴る。</summary>
    public void SetPad(int pad, PadSound? sound)
    {
        if (pad < 0 || pad >= PadCount)
        {
            throw new ArgumentOutOfRangeException(nameof(pad));
        }

        lock (_lock)
        {
            _pads[pad] = sound;
        }
    }

    /// <summary>パッドの音（空なら null）</summary>
    public PadSound? GetPad(int pad)
    {
        lock (_lock)
        {
            return pad >= 0 && pad < PadCount ? _pads[pad] : null;
        }
    }

    /// <summary>キットをまとめて読み込む。</summary>
    public void ApplyKit(KitSounds kit, string presetName)
    {
        ArgumentNullException.ThrowIfNull(kit);
        lock (_lock)
        {
            for (int i = 0; i < PadCount; i++)
            {
                _pads[i] = i < kit.Pads.Count ? kit.Pads[i] : null;
            }

            _style = kit.Style;
            _keyboardPad = Math.Clamp(kit.KeyboardPad, 0, PadCount - 1);
            _presetName = presetName ?? string.Empty;
        }
    }

    /// <inheritdoc />
    public void NoteOn(int note, float velocity)
    {
        int triggered = -1;
        lock (_lock)
        {
            if (_disposed || velocity <= 0)
            {
                return;
            }

            int pad = _style == SamplerPlayStyle.Pads ? PadOfNote(note) : _keyboardPad;
            PadSound? sound = pad >= 0 ? _pads[pad] : null;
            if (sound is null)
            {
                return;
            }

            // 同じノートの音は短く止めてから鳴らし直す（重なって大きくならないように）
            foreach (SamplerVoice voice in _voices)
            {
                if (voice.Note == note)
                {
                    voice.Release(quick: true);
                }
                else if (_style == SamplerPlayStyle.Pads && sound.ChokeGroup > 0 && voice.ChokeGroup == sound.ChokeGroup)
                {
                    // 同時に鳴らさない組：同じ組の別のパッドの音を止める（開いたハイハットを閉じた音で止めるなど）
                    voice.Release(quick: true);
                }
            }

            if (_voices.Count >= MaxVoices)
            {
                // 一番古い音を止める
                SamplerVoice oldest = _voices.MinBy(v => v.Age)!;
                _voices.Remove(oldest);
            }

            double semitones = (_style == SamplerPlayStyle.Keyboard ? note - sound.RootNote : 0) + sound.Detune;
            _voices.Add(new SamplerVoice(sound, note, semitones, velocity, _age++));
            triggered = pad;
        }

        PadTriggered?.Invoke(this, triggered);
    }

    /// <inheritdoc />
    public void NoteOff(int note)
    {
        lock (_lock)
        {
            foreach (SamplerVoice voice in _voices)
            {
                if (voice.Note != note || voice.IsReleasing || !voice.StopsOnRelease)
                {
                    continue;
                }

                if (_sustain)
                {
                    voice.IsSustained = true;
                }
                else
                {
                    voice.Release(quick: false);
                }
            }
        }
    }

    /// <inheritdoc />
    public void AllNotesOff()
    {
        lock (_lock)
        {
            _sustain = false;
            foreach (SamplerVoice voice in _voices)
            {
                voice.Release(quick: true);
            }
        }
    }

    /// <inheritdoc />
    public void SetPitchBend(float semitones)
    {
        lock (_lock)
        {
            _pitchBend = float.IsFinite(semitones) ? Math.Clamp(semitones, -24f, 24f) : 0;
        }
    }

    /// <inheritdoc />
    public void SetControl(int controller, float value)
    {
        float v = float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0f;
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
                    SetSustain(v >= 0.5f);
                    break;
                default:
                    // モジュレーションなど、サンプラーでは使わないもの
                    break;
            }
        }
    }

    /// <inheritdoc />
    public void LoadPreset(string presetName)
    {
        KitSounds? kit = presetName is null ? null : _kits?.Find(presetName);
        if (kit is not null)
        {
            ApplyKit(kit, presetName!);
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

            foreach (SamplerVoice voice in _voices)
            {
                voice.Render(buffer, _pitchBend);
            }

            _voices.RemoveAll(v => v.IsFinished);
            float left = _volume * Math.Min(1f, 2f * (1f - _pan));
            float right = _volume * Math.Min(1f, 2f * _pan);
            for (int i = 0; i + 1 < buffer.Length; i += 2)
            {
                buffer[i] *= left;
                buffer[i + 1] *= right;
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

    private void SetSustain(bool on)
    {
        _sustain = on;
        if (on)
        {
            return;
        }

        // ペダルを離したら、待っていた音を止める
        foreach (SamplerVoice voice in _voices)
        {
            if (voice.IsSustained)
            {
                voice.IsSustained = false;
                voice.Release(quick: false);
            }
        }
    }
}
