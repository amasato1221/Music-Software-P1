using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.AudioEdit.Pages;

/// <summary>まだ作っていないページの代わり（音はそのまま通す）。</summary>
public sealed class PlaceholderEditPage : ObservableObject, IAudioEditPage
{
    /// <summary>作成する。</summary>
    /// <param name="title">切替ボタンに出す名前</param>
    /// <param name="message">画面に出す説明</param>
    public PlaceholderEditPage(string title, string message)
    {
        Title = title ?? throw new ArgumentNullException(nameof(title));
        Message = message ?? throw new ArgumentNullException(nameof(message));
    }

    /// <inheritdoc />
    public string Title { get; }

    /// <summary>画面に出す説明</summary>
    public string Message { get; }

    /// <inheritdoc />
    public bool HasPendingEdits => false;

    /// <inheritdoc />
    public void Load(AudioClip? clip)
    {
    }

    /// <inheritdoc />
    public Func<AudioClip, AudioClip> CreateRenderer() => clip => clip;
}
