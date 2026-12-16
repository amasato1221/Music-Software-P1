using System.Collections.Concurrent;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Effects;
using MusicSoftware.Audio.Music;
using NAudio.Wave;

namespace MusicSoftware.Synth.Engine;

/// <summary>
/// シンセサイザーの音源（減算式、最大16音）。<see cref="ISynthesizer"/> としてシーケンサーからも使う。
/// NoteOn などは UI・MIDI スレッドから呼ばれるため命令キューに積み、<see cref="Read"/> の先頭でまとめて処理する。
/// </summary>
public sealed class SynthEngine : ISynthesizer, IArpTarget
{
    /// <summary>同時発音数</summary>
    public const int MaxVoices = 16;

    /// <summary>サンプリング周波数</summary>
    public const int SampleRate = 48000;

    /// <summary>オシロスコープ用に残すサンプル数</summary>
    public const int ScopeLength = 2048;

    /// <summary>LFO の深さ 1 のときの音程の揺れ（半音）</summary>
    internal const double LfoPitchSemitones = 1;

    /// <summary>LFO の深さ 1 のときのカットオフの揺れ（オクターブ）</summary>
    internal const double LfoFilterOctaves = 3;

    private readonly ConcurrentQueue<Command> _commands = new();
    private readonly Voice[] _voices = new Voice[MaxVoices];
    private readonly Arpeggiator _arp = new();
    private readonly Lfo _lfo = new();
    private readonly List<int> _monoStack = new(16);
    private readonly float[] _scope = new float[ScopeLength];
    private readonly IPresetSource? _presets;
    private readonly SynthEffects _effects = new(SampleRate);
    private SynthPatch _patch = new();
    private long _order;
    private bool _sustain;
    private float _pitchBend;
    private float _modWheel;
    private float _volume = 1f;
    private float _pan = 0.5f;
    private int _scopeWrite;
    private float _lastArpVelocity = 0.8f;
    private volatile string _presetName = string.Empty;
    private volatile bool _disposed;
    private volatile ISampleTap? _tap;

    /// <summary>作成する。</summary>
    /// <param name="presets">プリセットの取り出し元（null ならプリセットなし）</param>
    public SynthEngine(IPresetSource? presets = null)
    {
        _presets = presets;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, 2);
        for (int i = 0; i < MaxVoices; i++)
        {
            _voices[i] = new Voice(i);
        }
    }

    private enum CommandType
    {
        NoteOn,
        NoteOff,
        AllNotesOff,
        PitchBend,
        Control,
        Patch,
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat { get; }

    /// <inheritdoc />
    public string PresetName => _presetName;

    /// <inheritdoc />
    public IReadOnlyList<string> PresetNames => _presets?.Names ?? Array.Empty<string>();

    /// <summary>今の音色（音声スレッドへ反映済みのもの。確認用）</summary>
    internal SynthPatch CurrentPatch => _patch;

    /// <summary>鳴っている（リリース中を含む）ボイスの数（音声スレッドの状態。確認用）</summary>
    internal int ActiveVoiceCount => _voices.Count(v => v.IsActive);

    /// <summary>鳴っている（リリース中を含む）ノート番号（確認用）</summary>
    internal IReadOnlyList<int> ActiveNotes => _voices.Where(v => v.IsActive).Select(v => v.Note).ToList();

    /// <summary>ボイス（確認用）</summary>
    internal IReadOnlyList<Voice> Voices => _voices;

    /// <summary>アルペジエーター（確認用）</summary>
    internal Arpeggiator Arpeggiator => _arp;

    /// <summary>出力の写しを渡す先（WAV の録音。null なら渡さない）。音声スレッドから呼ばれる。</summary>
    public ISampleTap? Tap
    {
        get => _tap;
        set => _tap = value;
    }

    /// <summary>エフェクト（確認用）</summary>
    internal SynthEffects Effects => _effects;

    /// <inheritdoc />
    public void NoteOn(int note, float velocity)
    {
        if (NoteUtil.IsValid(note))
        {
            _commands.Enqueue(new Command(CommandType.NoteOn, note, Math.Clamp(velocity, 0f, 1f)));
        }
    }

    /// <inheritdoc />
    public void NoteOff(int note)
    {
        if (NoteUtil.IsValid(note))
        {
            _commands.Enqueue(new Command(CommandType.NoteOff, note, 0));
        }
    }

    /// <inheritdoc />
    public void AllNotesOff() => _commands.Enqueue(new Command(CommandType.AllNotesOff, 0, 0));

    /// <inheritdoc />
    public void SetPitchBend(float semitones) => _commands.Enqueue(new Command(CommandType.PitchBend, 0, semitones));

    /// <inheritdoc />
    public void SetControl(int controller, float value) =>
        _commands.Enqueue(new Command(CommandType.Control, controller, Math.Clamp(value, 0f, 1f)));

    /// <summary>音色を変える（複製して渡す）。</summary>
    /// <param name="patch">音色</param>
    /// <param name="presetName">プリセット名（null なら名前は変えない）</param>
    public void SetPatch(SynthPatch patch, string? presetName = null)
    {
        ArgumentNullException.ThrowIfNull(patch);
        if (presetName is not null)
        {
            _presetName = presetName;
        }

        _commands.Enqueue(new Command(CommandType.Patch, 0, 0, patch.Clone().Normalize()));
    }

    /// <inheritdoc />
    public void LoadPreset(string presetName)
    {
        SynthPatch? patch = presetName is null ? null : _presets?.Find(presetName);
        if (patch is not null)
        {
            SetPatch(patch, presetName);
        }
    }

    /// <summary>オシロスコープ用に、直近の出力（左右の平均）を古い順に写す。</summary>
    /// <param name="destination">写し先（長さは <see cref="ScopeLength"/> 以下）</param>
    public void CopyScope(float[] destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        int count = Math.Min(destination.Length, ScopeLength);
        int start = _scopeWrite - count + ScopeLength;
        for (int i = 0; i < count; i++)
        {
            destination[i] = _scope[(start + i) % ScopeLength];
        }
    }

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        ProcessCommands();
        SynthPatch patch = _patch;
        int frames = buffer.Length / 2;
        float master = (float)patch.MasterVolume * _volume;
        float left = master * Math.Min(1f, 2f * (1f - _pan));
        float right = master * Math.Min(1f, 2f * _pan);
        double depth = Math.Min(1.0, patch.LfoDepth + _modWheel);

        for (int frame = 0; frame < frames; frame++)
        {
            if (patch.ArpEnabled)
            {
                _arp.Process(patch, SampleRate, this);
            }

            double lfo = _lfo.Next(patch.LfoRate, SampleRate) * depth;
            var mod = new Modulation(
                _pitchBend + (patch.LfoTarget == LfoTarget.Pitch ? lfo * LfoPitchSemitones : 0),
                patch.LfoTarget == LfoTarget.Filter ? lfo * LfoFilterOctaves : 0,
                patch.LfoTarget == LfoTarget.Volume ? (float)(1 - depth * 0.5 + lfo * 0.5) : 1f);

            float sumLeft = 0;
            float sumRight = 0;
            for (int i = 0; i < MaxVoices; i++)
            {
                (float l, float r) = _voices[i].Render(patch, mod, SampleRate);
                sumLeft += l;
                sumRight += r;
            }

            // 大きすぎる音はやわらかく抑える
            buffer[frame * 2] = SoftClip(sumLeft);
            buffer[frame * 2 + 1] = SoftClip(sumRight);
        }

        // コーラス → ディレイ → リバーブ（使わないものは素通し）
        Span<float> stereo = buffer[..(frames * 2)];
        _effects.Process(stereo);

        for (int frame = 0; frame < frames; frame++)
        {
            float l = buffer[frame * 2];
            float r = buffer[frame * 2 + 1];
            buffer[frame * 2] = l * left;
            buffer[frame * 2 + 1] = r * right;
            _scope[_scopeWrite] = (l + r) * 0.5f * master;
            _scopeWrite = (_scopeWrite + 1) % ScopeLength;
        }

        // 端数（奇数個）は無音で埋める
        for (int i = frames * 2; i < buffer.Length; i++)
        {
            buffer[i] = 0;
        }

        _tap?.Write(buffer[..(frames * 2)]);

        return buffer.Length;
    }

    /// <summary>すべての音を止める（以後 Read は無音を返す）。</summary>
    public void Dispose()
    {
        _disposed = true;
        AllNotesOff();
    }

    /// <inheritdoc />
    void IArpTarget.ArpNoteOn(int note) => VoiceNoteOn(note, _lastArpVelocity);

    /// <inheritdoc />
    void IArpTarget.ArpNoteOff(int note) => ReleaseVoices(note);

    /// <summary>大きな値をなめらかに ±1 に収める。</summary>
    internal static float SoftClip(float x)
    {
        if (x > 1f)
        {
            return 1f;
        }

        if (x < -1f)
        {
            return -1f;
        }

        return x * (1.5f - 0.5f * x * x);
    }

    private void ProcessCommands()
    {
        while (_commands.TryDequeue(out Command command))
        {
            switch (command.Type)
            {
                case CommandType.NoteOn:
                    HandleNoteOn(command.Data, command.Value);
                    break;
                case CommandType.NoteOff:
                    HandleNoteOff(command.Data);
                    break;
                case CommandType.AllNotesOff:
                    KillAll();
                    break;
                case CommandType.PitchBend:
                    _pitchBend = command.Value;
                    break;
                case CommandType.Control:
                    HandleControl(command.Data, command.Value);
                    break;
                default:
                    HandlePatch(command.Patch!);
                    break;
            }
        }

        if (_disposed)
        {
            KillAll();
        }
    }

    private void HandleNoteOn(int note, float velocity)
    {
        if (_disposed)
        {
            return;
        }

        if (_patch.ArpEnabled)
        {
            _lastArpVelocity = velocity;
            _arp.NoteOn(note);
            return;
        }

        if (_patch.VoiceMode == VoiceMode.Poly)
        {
            VoiceNoteOn(note, velocity);
            return;
        }

        // モノ・レガート：押さえている鍵盤を積み、最後に押したものを鳴らす
        Voice voice = _voices[0];
        bool legato = _patch.VoiceMode == VoiceMode.Legato && _monoStack.Count > 0 && voice.IsActive;
        double? glideFrom = voice.IsActive ? voice.CurrentPitch : null;
        _monoStack.Remove(note);
        _monoStack.Add(note);
        voice.Start(note, velocity, ++_order, glideFrom, !legato, _patch, SampleRate);
    }

    private void HandleNoteOff(int note)
    {
        if (_patch.ArpEnabled)
        {
            _arp.NoteOff(note);
            return;
        }

        if (_patch.VoiceMode == VoiceMode.Poly)
        {
            ReleaseVoices(note);
            return;
        }

        Voice voice = _voices[0];
        bool wasTop = _monoStack.Count > 0 && _monoStack[^1] == note;
        _monoStack.Remove(note);
        if (!wasTop)
        {
            return;
        }

        if (_monoStack.Count > 0)
        {
            // まだ押さえている鍵盤の音に戻る（レガートならエンベロープを続ける）
            int back = _monoStack[^1];
            bool retrigger = _patch.VoiceMode == VoiceMode.Mono;
            voice.Start(back, voice.Velocity, ++_order, voice.CurrentPitch, retrigger, _patch, SampleRate);
        }
        else
        {
            ReleaseVoices(note);
        }
    }

    /// <summary>ポリで鳴らす：同じノート → 空き → 最も古いボイスの順に割り当てる。</summary>
    private void VoiceNoteOn(int note, float velocity)
    {
        Voice? target = null;
        Voice? free = null;
        Voice oldest = _voices[0];
        foreach (Voice v in _voices)
        {
            if (v.IsActive && v.Note == note)
            {
                target = v;
                break;
            }

            if (!v.IsActive && free is null)
            {
                free = v;
            }

            if (v.StartOrder < oldest.StartOrder)
            {
                oldest = v;
            }
        }

        target ??= free;
        if (target is null)
        {
            // ボイススティール：最も古く鳴り始めたボイスを奪う
            oldest.Kill();
            target = oldest;
        }

        target.Start(note, velocity, ++_order, null, true, _patch, SampleRate);
    }

    /// <summary>指定のノートを離す。サステインペダル中は保留する。</summary>
    private void ReleaseVoices(int note)
    {
        foreach (Voice v in _voices)
        {
            if (v.IsActive && v.Note == note && v.IsHeld)
            {
                if (_sustain)
                {
                    v.IsHeld = false;
                    v.IsSustained = true;
                }
                else
                {
                    v.Release();
                }
            }
        }
    }

    private void HandleControl(int controller, float value)
    {
        switch (controller)
        {
            case 1:
                _modWheel = value;
                break;
            case 7:
                _volume = value;
                break;
            case 10:
                _pan = value;
                break;
            case 64:
                _sustain = value >= 0.5f;
                if (!_sustain)
                {
                    foreach (Voice v in _voices)
                    {
                        if (v.IsSustained)
                        {
                            v.Release();
                        }
                    }
                }

                break;
        }
    }

    private void HandlePatch(SynthPatch patch)
    {
        bool modeChanged = patch.VoiceMode != _patch.VoiceMode || patch.ArpEnabled != _patch.ArpEnabled;
        if (modeChanged)
        {
            // 発音方式が変わったら、鳴っている音を離して状態を作り直す
            _arp.Clear(this);
            _monoStack.Clear();
            foreach (Voice v in _voices)
            {
                v.Release();
            }
        }

        _patch = patch;
        _lfo.Waveform = patch.LfoWaveform;
        _effects.Apply(patch);
        foreach (Voice v in _voices)
        {
            v.ApplyPatch(patch, SampleRate);
        }
    }

    private void KillAll()
    {
        // 残響・やまびこも消す（すべての音を止める・停止で余韻が残らないように）
        _effects.Reset();
        _arp.Clear(this);
        _monoStack.Clear();
        foreach (Voice v in _voices)
        {
            v.Kill();
        }
    }

    private readonly record struct Command(CommandType Type, int Data, float Value, SynthPatch? Patch = null);
}
