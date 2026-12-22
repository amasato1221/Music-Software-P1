using System.Text;

namespace MusicSoftware.Recorder.Platform;

/// <summary>録音モードが使うファイル操作（テストで失敗を再現できるよう抽象化）。</summary>
public interface IRecorderFileSystem
{
    /// <summary>ファイルがあるか</summary>
    bool FileExists(string path);

    /// <summary>フォルダがあるか</summary>
    bool DirectoryExists(string path);

    /// <summary>フォルダを作る（あれば何もしない）</summary>
    void CreateDirectory(string path);

    /// <summary>フォルダ内のファイル（直下のみ）</summary>
    IEnumerable<string> EnumerateFiles(string directory, string pattern);

    /// <summary>名前を変える／移動する（上書きしない）</summary>
    void Move(string source, string destination);

    /// <summary>写す（上書きしない。元のファイルは残す）</summary>
    void Copy(string source, string destination);

    /// <summary>完全に削除する（作りかけのファイルの後始末用。録音の削除はごみ箱を使う）</summary>
    void Delete(string path);

    /// <summary>書き込み用に新しく作る（あれば上書き）</summary>
    Stream Create(string path);

    /// <summary>テキストを読む（UTF-8）</summary>
    string ReadAllText(string path);

    /// <summary>テキストを書く（UTF-8、BOMなし）</summary>
    void WriteAllText(string path, string content);

    /// <summary>ファイルの大きさ（バイト）</summary>
    long GetLength(string path);

    /// <summary>最終更新日時</summary>
    DateTime GetLastWriteTime(string path);
}

/// <summary>実際のファイルシステムを使う実装。</summary>
public sealed class PhysicalRecorderFileSystem : IRecorderFileSystem
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

    /// <summary>共有のインスタンス</summary>
    public static PhysicalRecorderFileSystem Instance { get; } = new();

    /// <inheritdoc />
    public bool FileExists(string path) => File.Exists(path);

    /// <inheritdoc />
    public bool DirectoryExists(string path) => Directory.Exists(path);

    /// <inheritdoc />
    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    /// <inheritdoc />
    public IEnumerable<string> EnumerateFiles(string directory, string pattern) => Directory.EnumerateFiles(directory, pattern);

    /// <inheritdoc />
    public void Move(string source, string destination) => File.Move(source, destination, overwrite: false);

    /// <inheritdoc />
    public void Copy(string source, string destination) => File.Copy(source, destination, overwrite: false);

    /// <inheritdoc />
    public void Delete(string path) => File.Delete(path);

    /// <inheritdoc />
    public Stream Create(string path) => new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.Read);

    /// <inheritdoc />
    public string ReadAllText(string path) => File.ReadAllText(path, Utf8NoBom);

    /// <inheritdoc />
    public void WriteAllText(string path, string content) => File.WriteAllText(path, content, Utf8NoBom);

    /// <inheritdoc />
    public long GetLength(string path) => new FileInfo(path).Length;

    /// <inheritdoc />
    public DateTime GetLastWriteTime(string path) => File.GetLastWriteTime(path);
}
