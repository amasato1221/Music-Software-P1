namespace MusicSoftware.Synth.Presets;

/// <summary>プリセットの読み書きに使うファイル操作（テストで失敗を再現するために差し替えられる）。</summary>
internal interface IPresetFileSystem
{
    bool DirectoryExists(string path);

    IEnumerable<string> EnumerateFiles(string directory, string pattern);

    bool FileExists(string path);

    string ReadAllText(string path);

    void WriteAllText(string path, string content);

    void CreateDirectory(string path);

    void DeleteFile(string path);
}

/// <summary>実際のファイルを操作する。</summary>
internal sealed class PhysicalPresetFileSystem : IPresetFileSystem
{
    /// <summary>共有のインスタンス</summary>
    public static PhysicalPresetFileSystem Instance { get; } = new();

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public IEnumerable<string> EnumerateFiles(string directory, string pattern) => Directory.EnumerateFiles(directory, pattern);

    public bool FileExists(string path) => File.Exists(path);

    public string ReadAllText(string path) => File.ReadAllText(path);

    // UTF-8（BOM なし）で書く
    public void WriteAllText(string path, string content) => File.WriteAllText(path, content);

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    public void DeleteFile(string path) => File.Delete(path);
}
