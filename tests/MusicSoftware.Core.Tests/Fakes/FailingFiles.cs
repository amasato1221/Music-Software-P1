using MusicSoftware.Core.Util;

namespace MusicSoftware.Core.Tests.Fakes;

/// <summary>指定した操作で例外を投げるファイル操作（それ以外は本物）。</summary>
internal sealed class FailingFiles : IFileOperations
{
    private readonly string _failOn;
    private readonly Exception _exception;

    public FailingFiles(string failOn, Exception exception)
    {
        _failOn = failOn;
        _exception = exception;
    }

    private void Check(string op)
    {
        if (op == _failOn) throw _exception;
    }

    public bool Exists(string path) { Check(nameof(Exists)); return FileOperations.Instance.Exists(path); }
    public string ReadAllText(string path) { Check(nameof(ReadAllText)); return FileOperations.Instance.ReadAllText(path); }
    public void WriteAllText(string path, string content) { Check(nameof(WriteAllText)); FileOperations.Instance.WriteAllText(path, content); }
    public void AppendAllText(string path, string content) { Check(nameof(AppendAllText)); FileOperations.Instance.AppendAllText(path, content); }
    public void Move(string source, string destination) { Check(nameof(Move)); FileOperations.Instance.Move(source, destination); }
    public void Copy(string source, string destination) { Check(nameof(Copy)); FileOperations.Instance.Copy(source, destination); }
    public void Delete(string path) { Check(nameof(Delete)); FileOperations.Instance.Delete(path); }
    public void CreateDirectory(string path) { Check(nameof(CreateDirectory)); FileOperations.Instance.CreateDirectory(path); }
    public IEnumerable<string> EnumerateFiles(string directory, string pattern) { Check(nameof(EnumerateFiles)); return FileOperations.Instance.EnumerateFiles(directory, pattern); }
}
