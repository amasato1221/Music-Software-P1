using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Recovery;
using MusicSoftware.Core.Services;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer;

/// <summary>
/// シーケンサーモードの窓口（IModeModule）。ITrackImportSink も実装しているので、シェルがほかのモードからのトラックの追加先につなぐ。
/// ISampleSongHost は、ようこそ画面の「サンプル曲を開く」の受け口。IAutoSaveSource は、保存していない曲の自動保存と復元の窓口。
/// </summary>
public sealed class SequencerModule : IModeModule, IUndoableMode, IFullScreenMode, ITrackImportSink, ISampleSongHost, IAutoSaveSource
{
    private readonly ModeContext _context;
    private bool _active;
    private bool _synthsRefreshed;

    /// <summary>作成する。</summary>
    public SequencerModule(ModeContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        Sequencer = new SequencerViewModel(context);
    }

    /// <inheritdoc />
    public string Id => ModeIds.Sequencer;

    /// <inheritdoc />
    public string DisplayName => SequencerMode.DisplayName;

    /// <inheritdoc />
    public string Description => SequencerMode.Description;

    /// <inheritdoc />
    public int Order => SequencerMode.Order;

    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public object ViewModel => Sequencer;

    /// <summary>画面の状態</summary>
    public SequencerViewModel Sequencer { get; }

    /// <inheritdoc />
    public UndoHistory History => Sequencer.Document.History;

    /// <inheritdoc />
    public bool IsFullScreen => Sequencer.IsFullScreen;

    /// <inheritdoc />
    public event EventHandler? FullScreenChanged
    {
        add => Sequencer.FullScreenChanged += value;
        remove => Sequencer.FullScreenChanged -= value;
    }

    /// <inheritdoc />
    public void ExitFullScreen() => Sequencer.ExitFullScreen();

    /// <inheritdoc />
    public bool CanImport(TrackImportKind kind) => SequencerViewModel.CanImportTracks(kind);

    /// <inheritdoc />
    public TrackImportResult Import(TrackImportRequest request) => Sequencer.ImportTracks(request);

    /// <inheritdoc />
    public bool OpenSampleSong() => Sequencer.OpenSampleSong();

    /// <inheritdoc />
    public string AutoSaveId => Id;

    /// <inheritdoc />
    public string AutoSaveName => DisplayName;

    /// <inheritdoc />
    public bool HasUnsavedChanges => Sequencer.Document.IsDirty;

    /// <inheritdoc />
    public bool IsAutoSaveBusy => Sequencer.IsRecording;

    /// <inheritdoc />
    public AutoSaveSnapshot CaptureAutoSave() => Sequencer.CaptureAutoSave();

    /// <inheritdoc />
    public bool RestoreAutoSave(string content, string? originalPath) => Sequencer.RestoreAutoSave(content, originalPath);

    /// <summary>表示中か</summary>
    public bool IsActive => _active;

    /// <inheritdoc />
    public void OnActivated()
    {
        if (_active)
        {
            return;
        }

        _active = true;

        // 起動時はシンセのモードがつながる前に楽器を作っているため、最初に表示したときに作り直す
        if (!_synthsRefreshed && !Sequencer.IsPlaying)
        {
            Sequencer.RecreateSynths();
            _synthsRefreshed = true;
        }

        _context.MidiInput.MessageReceived += OnMidiMessage;
    }

    /// <inheritdoc />
    public void OnDeactivated()
    {
        if (!_active)
        {
            return;
        }

        _active = false;
        _context.MidiInput.MessageReceived -= OnMidiMessage;
    }

    /// <inheritdoc />
    public bool HandleKey(KeyInput key) => Sequencer.HandleKey(key);

    /// <inheritdoc />
    public Task<bool> CanCloseAsync() => Task.FromResult(Sequencer.ConfirmDiscard());

    /// <inheritdoc />
    public void SaveState() => Sequencer.SaveSettings();

    /// <inheritdoc />
    public void Dispose()
    {
        OnDeactivated();
        Sequencer.Dispose();
    }

    private void OnMidiMessage(object? sender, MidiMessage message) => Sequencer.OnMidiMessage(message);
}
