namespace MusicSoftware.Core.Platform;

/// <summary>
/// OS のファイル操作（エクスプローラー / Finder で見せる、ごみ箱へ移す）。
/// Windows と Mac で実装が違うため、画面側が OS に合った実装を渡す。
/// </summary>
public interface IDesktopShell
{
    /// <summary>ファイルなら選んだ状態で、フォルダならそのフォルダを開いて見せる。</summary>
    /// <param name="path">ファイルまたはフォルダ</param>
    void Reveal(string path);

    /// <summary>ファイルをごみ箱へ移す（元に戻せる削除）。</summary>
    /// <param name="path">ファイル</param>
    /// <exception cref="FileNotFoundException">ファイルがない</exception>
    /// <exception cref="IOException">移せなかった</exception>
    /// <exception cref="NotSupportedException">この環境ではごみ箱を使えない</exception>
    void MoveToTrash(string path);
}

/// <summary>ファイル操作を使えない環境（自動テストなど）の実装。</summary>
public sealed class UnsupportedDesktopShell : IDesktopShell
{
    /// <summary>共通のインスタンス</summary>
    public static UnsupportedDesktopShell Instance { get; } = new();

    private UnsupportedDesktopShell()
    {
    }

    /// <inheritdoc />
    public void Reveal(string path)
    {
        // 見せる手段がないので何もしない
    }

    /// <inheritdoc />
    public void MoveToTrash(string path) => throw new NotSupportedException("この環境ではごみ箱を使えません。");
}
