using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.FileOpen;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Recovery;
using MusicSoftware.Core.Services;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer;

/// <summary>
/// シーケンサーモードの窓口（IModeModule）。ITrackImportSink も実装しているので、シェルがほかのモードからのトラックの追加先につなぐ。
/// ISampleSongHost は、ようこそ画面の「サンプル曲を開く」の受け口。IAutoSaveSource は、保存していない曲の自動保存と復元の窓口。IUnsavedChangesMode は終了時のまとめての保存確認に使う。IFileOpenTarget は、曲ファイル（.msproj）のダブルクリックの受け口。
/// IAssetLoadTarget・IAudioImportTarget は、ほかのモードの「送る ▾」・ドラッグで音声ファイルを音声トラックとして受け取る口（Issue #114）。
/// ISongTempoSource は、録音の「曲のテンポに合わせる」へ曲のテンポと拍子を教える口（Issue #178）。
/// </summary>
public sealed class SequencerModule : IModeModule, IUndoableMode, IFullScreenMode, ITrackImportSink, ISampleSongHost, IAssetLoadTarget, IAudioImportTarget, ISoundSourceMode, IAutoSaveSource, IUnsavedChangesMode, IFileOpenTarget, IFileCommandMode, ISongTempoSource
{
    private readonly ModeContext _context;
    private bool _active;
    private bool _synthsRefreshed;
    private bool _inputDevicesRefreshed;

    /// <summary>作成する。</summary>
    public SequencerModule(ModeContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        Sequencer = new SequencerViewModel(context);
        Sequencer.PropertyChanged += OnViewModelPropertyChanged;
        Sequencer.FileUsed += (_, path) => FileUsed?.Invoke(this, path);
    }

    /// <inheritdoc />
    public event EventHandler<string>? FileUsed;

    /// <inheritdoc />
    public string? FileCommandName(FileCommand command) => command switch
    {
        FileCommand.New => "プロジェクト",
        FileCommand.Open => "プロジェクト",
        FileCommand.Save => "プロジェクト",
        FileCommand.SaveAs => "プロジェクト",
        _ => "音声ファイル",
    };

    /// <inheritdoc />
    public bool CanExecuteFileCommand(FileCommand command) => command != FileCommand.Export || !Sequencer.IsExporting;

    /// <inheritdoc />
    public void ExecuteFileCommand(FileCommand command)
    {
        switch (command)
        {
            case FileCommand.New:
                Sequencer.New();
                break;
            case FileCommand.Open:
                Sequencer.Open();
                break;
            case FileCommand.Save:
                Sequencer.Save();
                break;
            case FileCommand.SaveAs:
                Sequencer.SaveAs();
                break;
            default:
                _ = Sequencer.ExportAudioAsync();
                break;
        }
    }

    /// <inheritdoc />
    public bool OpenRecentFile(string path) => Sequencer.OpenFile(path);

    /// <inheritdoc />
    public SongTempo? CurrentTempo => new(Sequencer.Tempo, Sequencer.Numerator, Sequencer.Denominator);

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

    /// <summary>音声を受け取るときの送り先の名前</summary>
    public const string AudioLoadLabel = "シーケンサーの音声トラックへ";

    /// <inheritdoc />
    string IAssetLoadTarget.ModeId => ModeIds.Sequencer;

    /// <inheritdoc />
    public string? GetLoadLabel(AssetKind kind) => AssetKinds.IsAudio(kind) ? AudioLoadLabel : null;

    /// <inheritdoc />
    public bool LoadAsset(AssetReference asset)
    {
        ArgumentNullException.ThrowIfNull(asset);
        if (!AssetKinds.IsAudio(asset.Kind) || string.IsNullOrEmpty(asset.FilePath))
        {
            return false;
        }

        return ImportAudio(new[] { asset.FilePath }, asset.Bpm);
    }

    /// <inheritdoc />
    public void ImportAudioFiles(IReadOnlyList<string> filePaths)
    {
        ArgumentNullException.ThrowIfNull(filePaths);
        ImportAudio(filePaths);
    }

    /// <summary>
    /// 音声ファイルを1つずつ音声トラックにして曲の頭へ置く（まとめて1つの操作として元に戻せる）。
    /// 今のテンポのまま受け取る。元のテンポ（素材ブラウザの BPM）が分かっていれば、クリップを曲のテンポに合わせる（Issue #166）。
    /// 1つでも追加できたら true（結果はシーケンサーがステータスバーに出す）。
    /// </summary>
    private bool ImportAudio(IReadOnlyList<string> filePaths, double? sourceTempo = null)
    {
        if (filePaths.Count == 0)
        {
            return false;
        }

        ImportedTrack[] tracks = filePaths
            .Select(p => (ImportedTrack)new AudioTrackImport(Path.GetFileNameWithoutExtension(p), p, SourceTempo: sourceTempo))
            .ToArray();
        string source = filePaths.Count == 1 ? Path.GetFileName(filePaths[0]) : $"{filePaths.Count} 個の音声ファイル";
        return Sequencer.ImportTracks(new TrackImportRequest(source, Sequencer.Tempo, tracks)).Succeeded;
    }

    /// <inheritdoc />
    string IFileOpenTarget.ModeId => Id;

    /// <inheritdoc />
    public bool CanOpenFile(string path) => FileKinds.IsProject(path);

    /// <summary>曲ファイルを開く（一度に開ける曲は1つなので、最初の1つだけを開く）。</summary>
    public bool OpenFiles(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return paths.Count > 0 && Sequencer.OpenFile(paths[0]);
    }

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

        // 音声トラックへの録音に使う入力デバイスの一覧（最初に表示したときに取る）
        if (!_inputDevicesRefreshed)
        {
            Sequencer.AudioRecording.RefreshDevices();
            _inputDevicesRefreshed = true;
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
    public Task<bool> CanCloseAsync() => Task.FromResult(Sequencer.ConfirmSaveChanges());

    /// <inheritdoc />
    public string? UnsavedName => Sequencer.UnsavedName;

    /// <inheritdoc />
    public Task<bool> SaveChangesAsync() => Task.FromResult(Sequencer.Save());

    /// <inheritdoc />
    public void SaveState() => Sequencer.SaveSettings();

    /// <inheritdoc />
    public void Dispose()
    {
        OnDeactivated();
        Sequencer.Dispose();
    }

    /// <inheritdoc />
    public bool IsSounding => Sequencer.IsPlaying;

    /// <inheritdoc />
    public event EventHandler? SoundingChanged;

    /// <inheritdoc />
    public void StopSound()
    {
        // 停止ボタンと同じ。MIDI 録音中なら録音したノートはトラックに加える（録音したものは失わない）
        if (Sequencer.IsPlaying)
        {
            Sequencer.StopTransport();
        }
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Sequencer.IsPlaying))
        {
            SoundingChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnMidiMessage(object? sender, MidiMessage message) => Sequencer.OnMidiMessage(message);
}
