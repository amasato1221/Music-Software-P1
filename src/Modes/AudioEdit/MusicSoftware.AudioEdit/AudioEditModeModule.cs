using MusicSoftware.Audio.Modes;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Pages;
using MusicSoftware.AudioEdit.ViewModels;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;

namespace MusicSoftware.AudioEdit;

/// <summary>
/// オーディオ編集モード本体。試聴用の再生器を共通ミキサーへつなぐ。
/// IAssetLoadTarget・IAudioImportTarget は、ほかのモードの「送る ▾」・ドラッグで音声ファイルを開く口（Issue #114）。
/// IUndoableMode で Ctrl+Z／Ctrl+Y と「編集」メニューを画面の履歴へつなぐ（Issue #171）。
/// </summary>
public sealed class AudioEditModeModule : IModeModule, IUndoableMode, IAssetLoadTarget, IAudioImportTarget, ISoundSourceMode, IUnsavedChangesMode, IFileCommandMode
{
    private readonly IDisposable? _output;
    private bool _disposed;

    /// <summary>作成する。</summary>
    public AudioEditModeModule(ModeContext context, IAudioClipDecoder decoder, IReadOnlyList<IAudioEditPage> pages)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(decoder);
        ArgumentNullException.ThrowIfNull(pages);
        Player = new ClipPlayer();
        AudioEditViewModel = new AudioEditViewModel(pages, Player, decoder, context.Dialogs, context.Status, context.Logger,
            ensureOutput: () => OutputDeviceCheck.EnsureReady(context));
        AudioEditViewModel.PropertyChanged += OnViewModelPropertyChanged;
        AudioEditViewModel.FileUsed += (_, path) => FileUsed?.Invoke(this, path);

        try
        {
            _output = context.AudioOutput.AddSource(Player, AudioEditMode.DisplayName);
        }
        catch (Exception ex)
        {
            // 出力デバイスがなくても編集と保存はできるようにする
            context.Logger.Error("オーディオ編集の音を出力へつなげませんでした", ex);
            context.Status.ReportError("オーディオ編集の音を出力へつなげませんでした");
        }
    }

    /// <inheritdoc />
    public event EventHandler<string>? FileUsed;

    /// <inheritdoc />
    public string Id => AudioEditMode.Id;

    /// <inheritdoc />
    public string DisplayName => AudioEditMode.DisplayName;

    /// <inheritdoc />
    public string Description => AudioEditMode.Description;

    /// <inheritdoc />
    public int Order => AudioEditMode.Order;

    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public object ViewModel => AudioEditViewModel;

    /// <summary>画面の ViewModel</summary>
    public AudioEditViewModel AudioEditViewModel { get; }

    /// <inheritdoc />
    public UndoHistory History => AudioEditViewModel.History;

    /// <summary>試聴用の再生器</summary>
    internal ClipPlayer Player { get; }

    /// <inheritdoc />
    public string? FileCommandName(FileCommand command) => command switch
    {
        FileCommand.Open => "音声ファイル",
        FileCommand.Save or FileCommand.SaveAs => "編集した音",   // 保存はいつも保存先を選ぶ（元のファイルは上書きしない）
        _ => null,
    };

    /// <inheritdoc />
    public bool CanExecuteFileCommand(FileCommand command) =>
        (command == FileCommand.Open ? AudioEditViewModel.OpenCommand : AudioEditViewModel.SaveAsCommand).CanExecute(null);

    /// <inheritdoc />
    public void ExecuteFileCommand(FileCommand command) =>
        (command == FileCommand.Open ? AudioEditViewModel.OpenCommand : AudioEditViewModel.SaveAsCommand).Execute(null);

    /// <inheritdoc />
    public bool OpenRecentFile(string path) => AudioEditViewModel.OpenRecentFile(path);

    /// <inheritdoc />
    public void OnActivated()
    {
    }

    /// <inheritdoc />
    public void OnDeactivated() => AudioEditViewModel.Stop();   // 試聴なので、表示から外れたら止める（詳細設計書 2.21）

    /// <inheritdoc />
    public bool HandleKey(KeyInput key) => AudioEditViewModel.HandleKey(key);

    /// <inheritdoc />
    public Task<bool> CanCloseAsync() => AudioEditViewModel.ConfirmSaveChangesAsync();

    /// <inheritdoc />
    public string? UnsavedName => AudioEditViewModel.UnsavedName;

    /// <inheritdoc />
    public Task<bool> SaveChangesAsync() => AudioEditViewModel.SaveAsAsync();

    /// <inheritdoc />
    public void SaveState()
    {
        // 保存する設定はまだない
    }

    /// <summary>音声を受け取るときの送り先の名前</summary>
    public const string AudioLoadLabel = "オーディオ編集で開く";

    /// <inheritdoc />
    string IAssetLoadTarget.ModeId => AudioEditMode.Id;

    /// <inheritdoc />
    public string? GetLoadLabel(AssetKind kind) => AssetKinds.IsAudio(kind) ? AudioLoadLabel : null;

    /// <inheritdoc />
    public bool LoadAsset(AssetReference asset)
    {
        ArgumentNullException.ThrowIfNull(asset);
        if (!AssetKinds.IsAudio(asset.Kind) || string.IsNullOrEmpty(asset.FilePath) || !AudioEditViewModel.BeginOpenFile(asset.FilePath))
        {
            return false;
        }

        // 録音一覧の「編集…」からは「切り貼り」ページで開く（Issue #170）
        if (asset.OpenHint == AudioEditMode.CutPageHint
            && AudioEditViewModel.Pages.FirstOrDefault(p => p.Title == AudioEditMode.CutTitle) is { } cutPage)
        {
            AudioEditViewModel.SelectedPage = cutPage;
        }

        return true;
    }

    /// <summary>音声ファイルを開く（オーディオ編集は1つずつ扱うので先頭のファイルだけ）。</summary>
    public void ImportAudioFiles(IReadOnlyList<string> filePaths)
    {
        ArgumentNullException.ThrowIfNull(filePaths);
        if (filePaths.Count > 0)
        {
            AudioEditViewModel.BeginOpenFile(filePaths[0]);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        AudioEditViewModel.Stop();
        _output?.Dispose();
    }

    /// <inheritdoc />
    public bool IsSounding => AudioEditViewModel.IsPlaying;

    /// <inheritdoc />
    public event EventHandler? SoundingChanged;

    /// <inheritdoc />
    public void StopSound()
    {
        // 試聴を止める
        AudioEditViewModel.Stop();
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AudioEditViewModel.IsPlaying))
        {
            SoundingChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
