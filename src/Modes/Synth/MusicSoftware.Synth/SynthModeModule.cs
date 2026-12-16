using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Modes;
using MusicSoftware.Synth.Engine;
using MusicSoftware.Synth.Presets;
using MusicSoftware.Synth.ViewModels;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Synth;

/// <summary>
/// シンセサイザーモード本体。<see cref="ISynthesizerFactory"/> も実装しているため、
/// App がシーケンサー用の楽器の作成元として自動でつなぐ（詳細設計 2.6）。
/// <see cref="IAssetProvider"/> と <see cref="IAssetLoadTarget"/> も実装しているため、
/// 素材ブラウザにプリセットの一覧を知らせ、素材ブラウザからプリセットを読み込める。
/// </summary>
public sealed class SynthModeModule : IModeModule, IUndoableMode, ISynthesizerFactory, IAssetProvider, IAssetLoadTarget, ISoundSourceMode
{
    private readonly ModeContext _context;
    private readonly PresetRepository _presets;
    private readonly SynthEngine _engine;
    private readonly IDisposable? _output;
    private bool _midiSubscribed;
    private bool _midiHintShown;
    private bool _disposed;

    /// <summary>作成する。音源を共通ミキサーへつなぎ、前回の設定を元に戻す。</summary>
    /// <param name="context">共通サービス</param>
    /// <param name="presets">プリセットの保管場所</param>
    public SynthModeModule(ModeContext context, PresetRepository presets)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _presets = presets ?? throw new ArgumentNullException(nameof(presets));
        _engine = new SynthEngine(presets);
        SynthSettings settings = context.Settings.Load<SynthSettings>(ModeIds.Synth);
        var plugin = new SynthPluginViewModel(
            context.Vst3Host,
            source => context.AudioOutput.AddSource(source, SynthMode.DisplayName + "（VST3）"),
            context.Status,
            settings.Vst3Instrument);
        SynthViewModel = new SynthViewModel(
            _engine,
            presets,
            context.Dialogs,
            context.Status,
            context.Dispatcher,
            context.MidiInput,
            settings,
            plugin,
            new SynthSendTargets(context.TrackImportSink, context.Navigator, context.AudioSend, SynthMode.RecordingDirectory));

        try
        {
            _output = context.AudioOutput.AddSource(_engine, SynthMode.DisplayName);
        }
        catch (Exception ex)
        {
            // 出力デバイスがなくても画面は使えるようにする
            context.Logger.Error("シンセの音を出力へつなげませんでした", ex);
            context.Status.ReportError("シンセの音を出力へつなげませんでした");
        }
    }

    /// <inheritdoc />
    public string Id => ModeIds.Synth;

    /// <inheritdoc />
    public string DisplayName => SynthMode.DisplayName;

    /// <inheritdoc />
    public string Description => SynthMode.Description;

    /// <inheritdoc />
    public int Order => SynthMode.Order;

    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public object ViewModel => SynthViewModel;

    /// <summary>画面の ViewModel</summary>
    public SynthViewModel SynthViewModel { get; }

    /// <inheritdoc />
    public UndoHistory History => SynthViewModel.History;

    /// <summary>この画面で鳴らす音源（確認用）</summary>
    internal SynthEngine Engine => _engine;

    /// <inheritdoc />
    public void OnActivated()
    {
        // MIDI キーボードは表示中のモードだけが受け取る
        if (!_midiSubscribed)
        {
            _context.MidiInput.MessageReceived += OnMidiMessage;
            // 表示中に MIDI キーボードを抜き差ししても「MIDI: 接続中」の表示が合うようにする
            _context.MidiInput.DevicesChanged += OnMidiDevicesChanged;
            _midiSubscribed = true;
        }

        SynthViewModel.UpdateMidiStatus();
        if (!SynthViewModel.IsMidiConnected && !_midiHintShown)
        {
            _midiHintShown = true;
            _context.Status.Report("MIDI キーボードがつながっていません。つなぐと自動で使えます（PC キーボードと画面の鍵盤でも演奏できます）");
        }
    }

    /// <inheritdoc />
    public void OnDeactivated()
    {
        UnsubscribeMidi();

        // 別のタブでキーを離しても届かないため、押したままの PC キーを離す
        SynthViewModel.ReleasePcKeys();
    }

    /// <inheritdoc />
    public bool HandleKey(KeyInput key) => SynthViewModel.HandleKey(key);

    /// <inheritdoc />
    public Task<bool> CanCloseAsync() => Task.FromResult(true);

    /// <inheritdoc />
    public void SaveState() => _context.Settings.Save(ModeIds.Synth, SynthViewModel.CreateSettings());

    /// <inheritdoc />
    public ISynthesizer Create(string? presetName = null)
    {
        var engine = new SynthEngine(_presets);
        engine.LoadPreset(presetName ?? BuiltInPresets.DefaultName);
        return engine;
    }

    /// <inheritdoc />
    public string AssetSourceName => "シンセ";

    /// <inheritdoc />
    string IAssetLoadTarget.ModeId => ModeIds.Synth;

    /// <inheritdoc />
    public IReadOnlyList<AssetReference> ListAssets() =>
        _presets.Names.Select(n => new AssetReference(AssetKind.SynthPreset, n, null, n)).ToArray();

    /// <inheritdoc />
    public string? GetLoadLabel(AssetKind kind) => kind == AssetKind.SynthPreset ? "シンセで使う" : null;

    /// <inheritdoc />
    public bool LoadAsset(AssetReference asset)
    {
        ArgumentNullException.ThrowIfNull(asset);
        return asset.Kind == AssetKind.SynthPreset && SynthViewModel.LoadPreset(asset.Name);
    }

    /// <summary>鍵盤・パッドを押している間だけ鳴る音なので、ステータスバーの「再生中」には出さない（詳細設計書 2.21）。</summary>
    public bool IsSounding => false;

    /// <inheritdoc />
    public event EventHandler? SoundingChanged
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public void StopSound()
    {
        // 押したままの PC キーを離し、MIDI キーボードやサステインで残っている音も止める
        SynthViewModel.ReleasePcKeys();
        _engine.AllNotesOff();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        UnsubscribeMidi();
        SynthViewModel.Capture.Dispose();
        SynthViewModel.Plugin?.Dispose();
        _output?.Dispose();
        _engine.Dispose();
    }

    private void OnMidiMessage(object? sender, MidiMessage message) => SynthViewModel.HandleMidi(message);

    private void OnMidiDevicesChanged(object? sender, MidiDevicesChangedEventArgs e) => _context.Dispatcher.Post(SynthViewModel.UpdateMidiStatus);

    private void UnsubscribeMidi()
    {
        if (_midiSubscribed)
        {
            _context.MidiInput.MessageReceived -= OnMidiMessage;
            _context.MidiInput.DevicesChanged -= OnMidiDevicesChanged;
            _midiSubscribed = false;
        }
    }
}
