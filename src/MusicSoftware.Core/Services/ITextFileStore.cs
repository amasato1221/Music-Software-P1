using System.Text;

namespace MusicSoftware.Core.Services;

/// <summary>テキストファイルの読み書き（テストで差し替えるため抽象化）。</summary>
public interface ITextFileStore
{
    /// <summary>ファイルを読む。</summary>
    string ReadAllText(string path);

    /// <summary>ファイルに書く（UTF-8、BOMなし）。</summary>
    void WriteAllText(string path, string content);

    /// <summary>ファイルがあるかどうか。</summary>
    bool Exists(string path);
}

/// <summary>実際のファイルシステムを使う実装。</summary>
public sealed class TextFileStore : ITextFileStore
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

    /// <inheritdoc />
    public string ReadAllText(string path) => File.ReadAllText(path, Utf8NoBom);

    /// <inheritdoc />
    public void WriteAllText(string path, string content) => File.WriteAllText(path, content, Utf8NoBom);

    /// <inheritdoc />
    public bool Exists(string path) => File.Exists(path);
}
