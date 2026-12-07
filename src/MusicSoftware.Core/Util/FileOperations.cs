using System.Text;

namespace MusicSoftware.Core.Util;

/// <summary>
/// ファイル操作（テストで失敗を再現するために差し替えられるようにしたもの）。
/// </summary>
internal interface IFileOperations
{
    bool Exists(string path);

    string ReadAllText(string path);

    void WriteAllText(string path, string content);

    void AppendAllText(string path, string content);

    void Move(string source, string destination);

    void Copy(string source, string destination);

    void Delete(string path);

    void CreateDirectory(string path);

    IEnumerable<string> EnumerateFiles(string directory, string pattern);
}

/// <summary>実際のファイルシステムを使う実装。</summary>
internal sealed class FileOperations : IFileOperations
{
    public static readonly FileOperations Instance = new();

    public bool Exists(string path) => File.Exists(path);

    public string ReadAllText(string path) => File.ReadAllText(path);

    public void WriteAllText(string path, string content) => File.WriteAllText(path, content);

    public void AppendAllText(string path, string content) => File.AppendAllText(path, content, Encoding.UTF8);

    public void Move(string source, string destination) => File.Move(source, destination, overwrite: true);

    public void Copy(string source, string destination) => File.Copy(source, destination, overwrite: true);

    public void Delete(string path) => File.Delete(path);

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    public IEnumerable<string> EnumerateFiles(string directory, string pattern) => Directory.EnumerateFiles(directory, pattern);
}
