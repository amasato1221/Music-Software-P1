namespace MusicSoftware.Core.Modes;

/// <summary>
/// まだ実装されていないモード用の仮の実装。「準備中」画面を表示する。
/// 各モード担当は、自分のモードの実装ができたらこのクラスの代わりに本物を返す。
/// </summary>
public sealed class PlaceholderModeModule : IModeModule
{
    /// <summary>作成する。</summary>
    public PlaceholderModeModule(string id, string displayName, string description, int order)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("モードIDが空です。", nameof(id));
        }

        Id = id;
        DisplayName = displayName;
        Description = description;
        Order = order;
        ViewModel = new PlaceholderViewModel(displayName, description);
    }

    /// <inheritdoc />
    public string Id { get; }

    /// <inheritdoc />
    public string DisplayName { get; }

    /// <inheritdoc />
    public string Description { get; }

    /// <inheritdoc />
    public int Order { get; }

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public object ViewModel { get; }

    /// <summary>表示中かどうか（確認用）</summary>
    public bool IsActive { get; private set; }

    /// <inheritdoc />
    public void OnActivated() => IsActive = true;

    /// <inheritdoc />
    public void OnDeactivated() => IsActive = false;

    /// <inheritdoc />
    public bool HandleKey(KeyInput key) => false;

    /// <inheritdoc />
    public Task<bool> CanCloseAsync() => Task.FromResult(true);

    /// <inheritdoc />
    public void SaveState()
    {
        // 保存するものはない
    }

    /// <inheritdoc />
    public void Dispose()
    {
        // 解放するものはない
    }
}

/// <summary>「準備中」画面の表示内容。</summary>
/// <param name="Title">モード名</param>
/// <param name="Message">説明</param>
public sealed record PlaceholderViewModel(string Title, string Message);
