using MusicSoftware.Audio.Modes;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Pages;
using MusicSoftware.AudioEdit.ViewModels;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.AudioEdit;

/// <summary>オーディオ編集モード本体。試聴用の再生器を共通ミキサーへつなぐ。</summary>
public sealed class AudioEditModeModule : IModeModule, IUnsavedChangesMode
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

        try
        {
            _output = context.AudioOutput.AddSource(Player, AudioEditMode.DisplayName);
        }
        catch (Exception ex)
        {
            // 出力デバイスがなくても編集と保存はできるようにする
            context.Logger.Error("オーディオ編集の音を出力へつなげませんでした", ex);
            context.Status.Report("オーディオ編集の音を出力へつなげませんでした");
        }
    }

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

    /// <summary>試聴用の再生器</summary>
    internal ClipPlayer Player { get; }

    /// <inheritdoc />
    public void OnActivated()
    {
    }

    /// <inheritdoc />
    public void OnDeactivated() => AudioEditViewModel.Stop();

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
}
