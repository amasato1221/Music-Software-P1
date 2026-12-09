using System.Windows;
using System.Windows.Threading;
using MusicSoftware.Audio.Plugins;
using NAudio.Vst3;

namespace MusicSoftware.Shared.Wpf.Audio.Vst3;

/// <summary>
/// NAudio.Vst3 を使った VST3 ホスト（Windows のみ）。
/// VST3 の決まりに合わせ、読み込み・設定の出し入れ・画面・閉じる処理は UI スレッドで行う
/// （ファイル処理の裏スレッドから呼ばれたときは UI スレッドへ切り替える）。
/// </summary>
public sealed class WindowsVst3Host : IVst3Host
{
    private readonly Dispatcher _ui;

    /// <summary>作成する（UI スレッドで呼ぶ）。</summary>
    public WindowsVst3Host(Dispatcher ui)
    {
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
    }

    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public IReadOnlyList<Vst3PluginInfo> Scan() =>
        Vst3PluginScanner.EnumerateInstalled().Select(m => new Vst3PluginInfo(m.Path, m.Name)).ToList();

    /// <inheritdoc />
    public IVst3PluginInstance Load(string path, string? classId, int sampleRate, int maxBlockFrames, Vst3PluginKind kind = Vst3PluginKind.Effect) => OnUi(() =>
    {
        Vst3Module module = Vst3Module.Load(path);
        try
        {
            IReadOnlyList<Vst3ClassInfo> classes = module.GetClasses();
            Func<Vst3ClassInfo, bool> fits = kind == Vst3PluginKind.Instrument ? c => c.IsInstrument : c => c.IsEffect;
            Vst3ClassInfo? target = classes.FirstOrDefault(c => fits(c) && c.ClassId == classId)
                ?? classes.FirstOrDefault(fits)
                ?? throw new InvalidOperationException(kind == Vst3PluginKind.Instrument
                    ? "楽器として使えるプラグインではありません（エフェクトはミキサーや録音画面で使えます）。"
                    : "エフェクトとして使えるプラグインではありません（楽器はシーケンサーのトラックやシンセで使えます）。");
            Vst3Plugin plugin = module.CreatePlugin(target, sampleRate, maxBlockFrames);
            return new WindowsVst3Instance(this, module, plugin);
        }
        catch
        {
            module.Dispose();
            throw;
        }
    });

    /// <inheritdoc />
    public bool ShowEditor(IVst3PluginInstance instance, string title) =>
        OnUi(() => ((WindowsVst3Instance)instance).ShowEditor(title));

    /// <summary>UI スレッドで実行する。</summary>
    internal T OnUi<T>(Func<T> action) => _ui.CheckAccess() ? action() : _ui.Invoke(action);

    /// <summary>UI スレッドで実行する。</summary>
    internal void OnUi(Action action)
    {
        if (_ui.CheckAccess())
        {
            action();
        }
        else
        {
            _ui.Invoke(action);
        }
    }
}

/// <summary>読み込んだ VST3 プラグイン1つ（モジュールとプラグインと画面をまとめて持つ）。</summary>
internal sealed class WindowsVst3Instance : IVst3PluginInstance
{
    /// <summary>予定に積んだノートがこの数を超えたら、Process の後で予定表を空にする（溜まり続けないように）</summary>
    private const int ScheduleResetCount = 10000;

    private readonly WindowsVst3Host _host;
    private readonly Vst3Module _module;
    private readonly Vst3Plugin _plugin;
    private Vst3EditorWindow? _editor;
    private bool _disposed;

    // 以下は音声スレッドだけが使う（Process と同じスレッド）
    private long _position;
    private int _scheduled;

    public WindowsVst3Instance(WindowsVst3Host host, Vst3Module module, Vst3Plugin plugin)
    {
        _host = host;
        _module = module;
        _plugin = plugin;
    }

    public string Name => _plugin.ClassInfo.Name;

    public string ClassId => _plugin.ClassInfo.ClassId;

    public int SampleRate => _plugin.SampleRate;

    public int MaxBlockFrames => _plugin.MaxBlockSize;

    public int InputChannels => _plugin.InputChannelCount;

    public int OutputChannels => _plugin.OutputChannelCount;

    public double TailSeconds => _plugin.TailSamples == uint.MaxValue
        ? double.PositiveInfinity
        : _plugin.TailSamples / (double)Math.Max(1, _plugin.SampleRate);

    public void Process(ReadOnlySpan<float> input, Span<float> output, int frames)
    {
        _plugin.Process(input, output, frames);
        _position += frames;
        if (_scheduled > ScheduleResetCount)
        {
            // 積んだ予定はこの Process ですべて渡し終えているので、予定表を空にして位置を 0 に戻す
            _plugin.ResetEventSchedule();
            _position = 0;
            _scheduled = 0;
        }
    }

    // ノートは「今の位置」に予定として積み、次の Process の頭で鳴らす。
    // 実時間（Stopwatch）で位置を決める SendNoteOn は、書き出しのように実時間より速く回すとずれるため使わない。
    public void NoteOn(int note, float velocity)
    {
        _scheduled++;
        _plugin.ScheduleNoteOn(_position, note, velocity);
    }

    public void NoteOff(int note)
    {
        _scheduled++;
        _plugin.ScheduleNoteOff(_position, note);
    }

    public void ControlChange(int controller, double value) => _plugin.SendControlChange(controller, value);

    public void PitchBend(double normalized) => _plugin.SendPitchBend(normalized);

    public byte[] SaveState() => _host.OnUi(_plugin.SaveState);

    public void LoadState(byte[] state) => _host.OnUi(() => _plugin.LoadState(state));

    /// <summary>画面を開く（UI スレッド）。開いていれば前に出す。画面がなければ false。</summary>
    public bool ShowEditor(string title)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_editor is not null)
        {
            _editor.Activate();
            return true;
        }

        Vst3PluginView? view = _plugin.CreateView();
        if (view is null)
        {
            return false;
        }

        var window = new Vst3EditorWindow(view, title) { Owner = Application.Current?.MainWindow };
        window.Closed += (_, _) => _editor = null;
        _editor = window;
        window.Show();
        return true;
    }

    /// <summary>画面を閉じてからプラグイン、モジュールの順に閉じる（VST3 の決まり）。</summary>
    public void Dispose() => _host.OnUi(() =>
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _editor?.Close();
        _plugin.Dispose();
        _module.Dispose();
    });
}
