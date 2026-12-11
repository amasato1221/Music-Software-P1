using MeltySynth;
using MusicSoftware.Audio.Abstractions;
using NAudio.Wave;

namespace MusicSoftware.Audio.SoundFonts;

/// <summary>
/// SoundFont の GM 音色で鳴らす楽器（48kHz・ステレオ・float）。中身は MeltySynth。
/// 楽器の音色はチャンネル1、ドラムキットはチャンネル10で鳴らす。
/// 音源の波形は、音色を読み込んだとき（または最初の NoteOn）に裏のスレッドで読み始める。
/// 読み込みが終わるまでは待たずに無音を返し、その間の NoteOn は鳴らさない（再生や画面を止めないため）。
/// NoteOn などは別スレッド（音を作る処理）から呼ばれるため、ロックで保護する。
/// </summary>
public sealed class SoundFontSynthesizer : ISynthesizer
{
    /// <summary>サンプリング周波数</summary>
    public const int SampleRate = 48000;

    /// <summary>ピッチベンドの幅（半音、±）。ISynthesizer の約束（半音単位）をそのまま送れるよう広めにする。</summary>
    public const int PitchBendRange = 12;

    /// <summary>楽器の音色を鳴らすチャンネル（0 始まり）</summary>
    public const int MelodicChannel = 0;

    /// <summary>ドラムキットを鳴らすチャンネル（0 始まり。GM の10チャンネル）</summary>
    public const int DrumChannel = 9;

    private const int NoteOffCommand = 0x80;
    private const int NoteOnCommand = 0x90;
    private const int ControlChangeCommand = 0xB0;
    private const int ProgramChangeCommand = 0xC0;
    private const int PitchBendCommand = 0xE0;

    private readonly SoundFontBank _bank;
    private readonly object _lock = new();
    private Synthesizer? _engine;
    private GmPreset _preset;
    private float[] _left = Array.Empty<float>();
    private float[] _right = Array.Empty<float>();
    private bool _disposed;

    /// <summary>作成する。</summary>
    /// <param name="bank">音源</param>
    /// <param name="presetName">最初の音色（null や音源に無い名前なら最初の音色）</param>
    public SoundFontSynthesizer(SoundFontBank bank, string? presetName = null)
    {
        _bank = bank ?? throw new ArgumentNullException(nameof(bank));
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, 2);
        _preset = bank.Presets.Count > 0 ? bank.Presets[0] : default;
        if (presetName is not null && bank.Contains(presetName))
        {
            LoadPreset(presetName);
        }
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> PresetNames => _bank.PresetNames;

    /// <inheritdoc />
    public string PresetName
    {
        get
        {
            lock (_lock)
            {
                return _preset.Name;
            }
        }
    }

    /// <summary>音源の波形を読み込み済みで、音が出せる状態か（読み込みが終わった後、最初の操作か Read で true になる）。</summary>
    public bool IsLoaded
    {
        get
        {
            lock (_lock)
            {
                return _engine is not null;
            }
        }
    }

    /// <summary>今鳴らしているチャンネル（0 始まり）</summary>
    public int ActiveChannel
    {
        get
        {
            lock (_lock)
            {
                return ChannelOf(_preset);
            }
        }
    }

    /// <inheritdoc />
    public void NoteOn(int note, float velocity)
    {
        if (!IsMidiValue(note))
        {
            return;
        }

        lock (_lock)
        {
            Synthesizer? engine = EnsureEngine();
            int midiVelocity = Math.Max(1, (int)Math.Round(Math.Clamp(velocity, 0f, 1f) * 127));
            engine?.ProcessMidiMessage(ChannelOf(_preset), NoteOnCommand, note, midiVelocity);
        }
    }

    /// <inheritdoc />
    public void NoteOff(int note)
    {
        if (!IsMidiValue(note))
        {
            return;
        }

        lock (_lock)
        {
            _engine?.ProcessMidiMessage(ChannelOf(_preset), NoteOffCommand, note, 0);
        }
    }

    /// <inheritdoc />
    public void AllNotesOff()
    {
        lock (_lock)
        {
            _engine?.NoteOffAll(false);
        }
    }

    /// <inheritdoc />
    public void SetPitchBend(float semitones)
    {
        lock (_lock)
        {
            if (_engine is null)
            {
                return;
            }

            int value = Math.Clamp((int)Math.Round(8192 + (Math.Clamp(semitones, -PitchBendRange, PitchBendRange) / PitchBendRange * 8192)), 0, 16383);
            _engine.ProcessMidiMessage(ChannelOf(_preset), PitchBendCommand, value & 0x7F, value >> 7);
        }
    }

    /// <inheritdoc />
    public void SetControl(int controller, float value)
    {
        if (!IsMidiValue(controller))
        {
            return;
        }

        lock (_lock)
        {
            _engine?.ProcessMidiMessage(ChannelOf(_preset), ControlChangeCommand, controller, (int)Math.Round(Math.Clamp(value, 0f, 1f) * 127));
        }
    }

    /// <summary>音色を読み込む。音源に無い名前は無視する（今の音色のまま）。</summary>
    public void LoadPreset(string presetName)
    {
        if (!_bank.Contains(presetName) || !GmPresets.TryParse(presetName, out GmPreset preset))
        {
            return;
        }

        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _engine?.NoteOffAll(ChannelOf(_preset), false);
            _preset = preset;
            Synthesizer? engine = EnsureEngine();
            ApplyProgram(engine);
        }
    }

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        lock (_lock)
        {
            // 裏の読み込みが終わっていれば、ここで鳴らす準備をする（待たない）
            Synthesizer? engine = EnsureLoadedEngine();
            if (engine is null)
            {
                buffer.Clear();
                return buffer.Length;
            }

            int frames = buffer.Length / 2;
            if (_left.Length < frames)
            {
                _left = new float[frames];
                _right = new float[frames];
            }

            Span<float> left = _left.AsSpan(0, frames);
            Span<float> right = _right.AsSpan(0, frames);
            engine.Render(left, right);
            for (int i = 0; i < frames; i++)
            {
                buffer[2 * i] = left[i];
                buffer[(2 * i) + 1] = right[i];
            }

            // 奇数の端（ステレオ1組に満たない分）は無音
            buffer[(frames * 2)..].Clear();
            return buffer.Length;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            _engine = null;
        }
    }

    private static int ChannelOf(GmPreset preset) => preset.IsDrumKit ? DrumChannel : MelodicChannel;

    private static bool IsMidiValue(int value) => value is >= 0 and <= 127;

    /// <summary>鳴らす準備をする。波形がまだなら裏で読み込みを始め、待たずに null を返す。</summary>
    private Synthesizer? EnsureEngine()
    {
        if (_engine is not null || _disposed)
        {
            return _engine;
        }

        // 読み込みを始める（始めていれば何もしない。読めなかったときも読み直さない）。終わるのは待たない
        _ = _bank.LoadAsync();
        return EnsureLoadedEngine();
    }

    /// <summary>波形が読み込み済みなら鳴らす準備をする。読み込みは始めない。</summary>
    private Synthesizer? EnsureLoadedEngine()
    {
        if (_engine is not null || _disposed)
        {
            return _engine;
        }

        SoundFont? soundFont = _bank.TryGetSoundFont();
        if (soundFont is null)
        {
            return null;
        }

        var engine = new Synthesizer(soundFont, new SynthesizerSettings(SampleRate));

        // ピッチベンドの幅を両方のチャンネルで ±12 半音にする（RPN 0）
        foreach (int channel in new[] { MelodicChannel, DrumChannel })
        {
            engine.ProcessMidiMessage(channel, ControlChangeCommand, 101, 0);
            engine.ProcessMidiMessage(channel, ControlChangeCommand, 100, 0);
            engine.ProcessMidiMessage(channel, ControlChangeCommand, 6, PitchBendRange);
            engine.ProcessMidiMessage(channel, ControlChangeCommand, 38, 0);
        }

        _engine = engine;
        ApplyProgram(engine);
        return engine;
    }

    private void ApplyProgram(Synthesizer? engine)
    {
        if (engine is null)
        {
            return;
        }

        int channel = ChannelOf(_preset);
        engine.ProcessMidiMessage(channel, ControlChangeCommand, 0, 0);
        engine.ProcessMidiMessage(channel, ProgramChangeCommand, _preset.Number, 0);
    }
}

/// <summary>SoundFont の楽器を作る。シーケンサーの音色一覧に GM 音色を足すときに使う。</summary>
public sealed class SoundFontSynthesizerFactory : ISynthesizerFactory
{
    /// <summary>作成する。</summary>
    public SoundFontSynthesizerFactory(SoundFontBank bank)
    {
        Bank = bank ?? throw new ArgumentNullException(nameof(bank));
    }

    /// <summary>音源</summary>
    public SoundFontBank Bank { get; }

    /// <inheritdoc />
    public ISynthesizer Create(string? presetName = null) => new SoundFontSynthesizer(Bank, presetName);
}
