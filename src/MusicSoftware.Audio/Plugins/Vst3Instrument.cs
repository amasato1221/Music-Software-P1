using System.Collections.Concurrent;
using MusicSoftware.Audio.Abstractions;
using NAudio.Wave;

namespace MusicSoftware.Audio.Plugins;

/// <summary>
/// VST3 の楽器（ソフトシンセなど）を <see cref="ISynthesizer"/> として使う（シーケンサーのトラック、シンセタブ）。
/// 読み込みは UI スレッドで <see cref="EnsureLoaded"/> を呼んで行う。ノートなどはどのスレッドから送ってもよく、
/// いったん溜めて音声スレッドの Read の頭でプラグインへ渡す。
/// 読み込めていない・処理中にエラーが起きたときは無音を返す（再生全体は止めない）。
/// </summary>
public sealed class Vst3Instrument : ISynthesizer
{
    /// <summary>サンプリング周波数（共通ミキサーと同じ）</summary>
    public const int SampleRate = 48000;

    /// <summary>1回にプラグインへ渡す最大のフレーム数</summary>
    public const int MaxBlockFrames = 4096;

    /// <summary>音色名の頭に付ける文字（シーケンサーの音色欄で内蔵音色と見分ける）</summary>
    public const string LabelPrefix = "VST3: ";

    /// <summary>ピッチベンドの幅（半音。MIDI の標準の ±2）</summary>
    public const float PitchBendRange = 2f;

    private const int OutputChannels = 2;
    private const int MaxPluginChannels = 2;
    private const int NoteCount = 128;

    private readonly object _gate = new();
    private readonly IVst3Host _host;
    private readonly ConcurrentQueue<Command> _commands = new();
    private readonly bool[] _held = new bool[NoteCount];
    private readonly float[] _input = new float[MaxBlockFrames * MaxPluginChannels];
    private readonly float[] _output = new float[MaxBlockFrames * MaxPluginChannels];
    private IVst3PluginInstance? _instance;
    private byte[]? _state;
    private volatile string? _error;
    private bool _faulted;
    private bool _disposed;

    /// <summary>作成する（まだ読み込まない）。</summary>
    /// <param name="host">読み込みに使うホスト</param>
    /// <param name="pluginPath">.vst3 の場所</param>
    /// <param name="classId">プラグインの種類のID（不明なら null）</param>
    /// <param name="displayName">表示名（空ならファイル名）</param>
    /// <param name="state">保存しておいたプラグインの設定（なければ null）</param>
    public Vst3Instrument(IVst3Host host, string pluginPath, string? classId, string? displayName, byte[]? state)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginPath);
        PluginPath = pluginPath;
        ClassId = classId;
        // 保存したファイルを別の環境で開いても名前が出るよう、\ と / の両方を区切りとして扱う
        Name = string.IsNullOrWhiteSpace(displayName) ? Path.GetFileNameWithoutExtension(pluginPath.Replace('\\', '/')) : displayName;
        _state = state;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, OutputChannels);
    }

    /// <summary>保存しておいた情報から作る（まだ読み込まない）。</summary>
    public Vst3Instrument(IVst3Host host, Vst3PluginReference reference)
        : this(host, (reference ?? throw new ArgumentNullException(nameof(reference))).Path, reference.ClassId, reference.Name, reference.GetStateBytes())
    {
    }

    private enum CommandType
    {
        NoteOn,
        NoteOff,
        AllNotesOff,
        Control,
        PitchBend,
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat { get; }

    /// <summary>.vst3 の場所</summary>
    public string PluginPath { get; }

    /// <summary>プラグインの種類のID（読み込むと確定する）</summary>
    public string? ClassId { get; private set; }

    /// <summary>表示名</summary>
    public string Name { get; }

    /// <summary>読み込み済みか</summary>
    public bool IsLoaded => _instance is not null;

    /// <summary>読み込んだプラグイン（未読み込みなら null）。画面を開くときに使う。</summary>
    public IVst3PluginInstance? Instance => _instance;

    /// <summary>最後に起きた問題（読み込めない、設定を戻せない、処理中のエラーなど）。問題がなければ null。</summary>
    public string? LastError => _error;

    /// <summary>VST3 の音色はプラグインの画面で選ぶので、ここでは一覧を出さない。</summary>
    public IReadOnlyList<string> PresetNames => Array.Empty<string>();

    /// <summary>音色名（「VST3: 名前」）</summary>
    public string PresetName => LabelPrefix + Name;

    /// <summary>
    /// 読み込む（UI スレッドから呼ぶ）。読み込み済みなら何もしない。処理中のエラーで止まっていたら設定を引き継いで読み込み直す。
    /// 読み込めなければ false（理由は LastError）。
    /// </summary>
    public bool EnsureLoaded()
    {
        if (_disposed)
        {
            _error = "この楽器はすでに閉じています。";
            return false;
        }

        IVst3PluginInstance? current = _instance;
        if (current is not null && !_faulted)
        {
            return true;
        }

        byte[]? state = SaveState();
        IVst3PluginInstance created;
        try
        {
            created = _host.Load(PluginPath, ClassId, SampleRate, MaxBlockFrames, Vst3PluginKind.Instrument);
        }
        catch (Exception ex)
        {
            // どんな理由でも（ファイルがない、壊れている、エフェクトである等）再生は止めずに知らせる
            _error = $"楽器として読み込めませんでした: {ex.Message}";
            return false;
        }

        string? error = null;
        if (state is not null)
        {
            try
            {
                created.LoadState(state);
            }
            catch (Exception ex)
            {
                // 設定が戻せなくても楽器は使えるので、知らせたうえで初期設定のまま使う
                error = $"保存した設定を戻せませんでした: {ex.Message}";
            }
        }

        ClassId = created.ClassId;
        lock (_gate)
        {
            _instance = created;
            _faulted = false;
            Array.Clear(_held);
        }

        // 音声スレッドは _gate の中でだけプラグインを使うので、入れ替えたあとは古いものを安全に閉じられる
        current?.Dispose();
        _error = error;
        return true;
    }

    /// <summary>プラグインの今の設定を取り出す（UI スレッド）。取り出せなければ最後に取り出せた設定。</summary>
    public byte[]? SaveState()
    {
        IVst3PluginInstance? instance = _instance;
        if (instance is not null)
        {
            try
            {
                _state = instance.SaveState();
            }
            catch (Exception ex)
            {
                // 取り出せないときは前の設定を使う（保存のたびにエラーにはしない）
                _error = $"設定を取り出せませんでした: {ex.Message}";
            }
        }

        return _state;
    }

    /// <summary>保存用の情報を作る（今の設定を含む）。</summary>
    public Vst3PluginReference ToReference()
    {
        var reference = new Vst3PluginReference { Path = PluginPath, ClassId = ClassId, Name = Name };
        reference.SetStateBytes(SaveState());
        return reference;
    }

    /// <inheritdoc />
    public void NoteOn(int note, float velocity)
    {
        if (IsNote(note))
        {
            _commands.Enqueue(new Command(CommandType.NoteOn, note, Math.Clamp(velocity, 0f, 1f)));
        }
    }

    /// <inheritdoc />
    public void NoteOff(int note)
    {
        if (IsNote(note))
        {
            _commands.Enqueue(new Command(CommandType.NoteOff, note, 0));
        }
    }

    /// <inheritdoc />
    public void AllNotesOff() => _commands.Enqueue(new Command(CommandType.AllNotesOff, 0, 0));

    /// <inheritdoc />
    public void SetPitchBend(float semitones) =>
        _commands.Enqueue(new Command(CommandType.PitchBend, 0, Math.Clamp(0.5f + (semitones / (2 * PitchBendRange)), 0f, 1f)));

    /// <inheritdoc />
    public void SetControl(int controller, float value)
    {
        if (controller is >= 0 and < NoteCount)
        {
            _commands.Enqueue(new Command(CommandType.Control, controller, Math.Clamp(value, 0f, 1f)));
        }
    }

    /// <summary>VST3 の音色はプラグインの画面で選ぶので何もしない。</summary>
    public void LoadPreset(string presetName)
    {
    }

    /// <summary>
    /// 音を作る（音声スレッド）。溜まったノートなどを渡してからプラグインを回す。
    /// 楽器は鳴り続ける音源なので、いつも buffer の長さを返す（使えないときは無音）。
    /// </summary>
    public int Read(Span<float> buffer)
    {
        buffer.Clear();
        lock (_gate)
        {
            IVst3PluginInstance? instance = _instance;
            bool usable = instance is not null && !_faulted && !_disposed;
            DeliverCommands(usable ? instance : null);
            if (!usable || _faulted)
            {
                return buffer.Length;
            }

            Render(instance!, buffer);
        }

        return buffer.Length;
    }

    /// <summary>プラグインを閉じる。設定は残すので、閉じたあとも SaveState で取り出せる。</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        SaveState();
        IVst3PluginInstance? instance;
        lock (_gate)
        {
            instance = _instance;
            _instance = null;
            _disposed = true;
        }

        instance?.Dispose();
    }

    private static bool IsNote(int note) => note is >= 0 and < NoteCount;

    /// <summary>溜まった操作をプラグインへ渡す（plugin が null なら捨てる）。押している音を覚えておき、全部止めるときに使う。</summary>
    private void DeliverCommands(IVst3PluginInstance? plugin)
    {
        while (_commands.TryDequeue(out Command command))
        {
            try
            {
                Deliver(plugin, command);
            }
            catch (Exception ex)
            {
                // 音声スレッドで例外を投げると音全体が止まるため、この楽器だけ無音にする
                Fault($"ノートを渡せなかったため止めました: {ex.Message}");
                plugin = null;
            }
        }
    }

    private void Deliver(IVst3PluginInstance? plugin, Command command)
    {
        switch (command.Type)
        {
            case CommandType.NoteOn:
                _held[command.Number] = true;
                plugin?.NoteOn(command.Number, command.Value);
                break;
            case CommandType.NoteOff:
                _held[command.Number] = false;
                plugin?.NoteOff(command.Number);
                break;
            case CommandType.AllNotesOff:
                for (int n = 0; n < NoteCount; n++)
                {
                    if (_held[n])
                    {
                        _held[n] = false;
                        plugin?.NoteOff(n);
                    }
                }

                break;
            case CommandType.Control:
                plugin?.ControlChange(command.Number, command.Value);
                break;
            default:
                plugin?.PitchBend(command.Value);
                break;
        }
    }

    private void Render(IVst3PluginInstance instance, Span<float> buffer)
    {
        int inputChannels = instance.InputChannels;
        int outputChannels = instance.OutputChannels;
        if (inputChannels is < 0 or > MaxPluginChannels || outputChannels is < 1 or > MaxPluginChannels)
        {
            Fault($"対応していないチャンネル数です（入力 {inputChannels}、出力 {outputChannels}）。");
            return;
        }

        int block = Math.Min(MaxBlockFrames, instance.MaxBlockFrames);
        if (block < 1)
        {
            Fault("プラグインが処理できるフレーム数が 0 です。");
            return;
        }

        int frames = buffer.Length / OutputChannels;
        try
        {
            for (int start = 0; start < frames; start += block)
            {
                int n = Math.Min(block, frames - start);
                Span<float> output = _output.AsSpan(0, n * outputChannels);
                output.Clear();
                ReadOnlySpan<float> input = inputChannels == 0 ? ReadOnlySpan<float>.Empty : _input.AsSpan(0, n * inputChannels);
                instance.Process(input, output, n);
                Vst3Effect.MapChannels(output, outputChannels, buffer.Slice(start * OutputChannels, n * OutputChannels), OutputChannels, n);
            }
        }
        catch (Exception ex)
        {
            // 音声スレッドで例外を投げると音全体が止まるため、この楽器だけ無音にする
            buffer.Clear();
            Fault($"処理中にエラーが起きたため止めました: {ex.Message}");
        }
    }

    private void Fault(string message)
    {
        _faulted = true;
        _error = message;
    }

    private readonly record struct Command(CommandType Type, int Number, float Value);
}
