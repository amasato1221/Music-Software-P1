using MusicSoftware.Core.PhoneImport;

using MusicSoftware.Core.Tests.Fakes;

namespace MusicSoftware.Core.Tests.PhoneImport;

public sealed class PhoneImportReceiverTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeConverter _converter = new();
    private readonly List<string> _delivered = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 8, 15, 0, 0, TimeSpan.Zero));
    private Func<string, string> _deliver;

    public PhoneImportReceiverTests()
    {
        _deliver = path =>
        {
            _delivered.Add(path);
            return "入れました";
        };
    }

    public void Dispose() => _temp.Dispose();

    private string Inbox => Path.Combine(_temp.Path, "スマホから");

    private PhoneImportReceiver Create() => new(Inbox, _converter, p => _deliver(p), _time);

    private string WriteTemp(PhoneImportReceiver r, string content)
    {
        string temp = r.CreateTempPath();
        File.WriteAllText(temp, content);
        return temp;
    }

    [Fact]
    public void 作成_引数不正_例外()
    {
        Assert.Throws<ArgumentException>(() => new PhoneImportReceiver(" ", _converter, p => p));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportReceiver("x", null!, p => p));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportReceiver("x", _converter, null!));
        Assert.Equal("x", new PhoneImportReceiver("x", _converter, p => p).InboxFolder);
    }

    [Fact]
    public void 一時ファイル_フォルダを作る_毎回違う()
    {
        PhoneImportReceiver r = Create();
        string a = r.CreateTempPath();
        Assert.True(Directory.Exists(Inbox));
        Assert.NotEqual(a, r.CreateTempPath());
        Assert.EndsWith(".part", a);
    }

    [Fact]
    public void WAVはそのまま移して渡す()
    {
        PhoneImportReceiver r = Create();
        string temp = WriteTemp(r, "WAVDATA");
        PhoneImportResult result = r.Process(temp, "folder/テイク1.WAV");

        Assert.True(result.Success);
        Assert.Equal("入れました", result.Message);
        Assert.Equal(Path.Combine(Inbox, "テイク1.wav"), result.SavedPath);
        Assert.Equal("WAVDATA", File.ReadAllText(result.SavedPath!));
        Assert.False(File.Exists(temp));
        Assert.Empty(_converter.Calls);
        Assert.Equal(result.SavedPath, Assert.Single(_delivered));
        Assert.Equal(_time.GetLocalNow(), result.Time);
        Assert.Equal("folder/テイク1.WAV", result.OriginalName);
    }

    [Fact]
    public void m4aはWAVに変換_同じ名前は番号を付ける()
    {
        PhoneImportReceiver r = Create();
        PhoneImportResult first = r.Process(WriteTemp(r, "A"), "新規録音.m4a");
        string temp = WriteTemp(r, "B");
        PhoneImportResult second = r.Process(temp, "新規録音.m4a");

        Assert.Equal(Path.Combine(Inbox, "新規録音.wav"), first.SavedPath);
        Assert.Equal(Path.Combine(Inbox, "新規録音 (2).wav"), second.SavedPath);
        Assert.Equal("converted:B", File.ReadAllText(second.SavedPath!));
        Assert.False(File.Exists(temp));
        Assert.Equal(2, _converter.Calls.Count);
    }

    [Fact]
    public void 変換に失敗_保存せず失敗を返す()
    {
        _converter.Fail = true;
        PhoneImportReceiver r = Create();
        string temp = WriteTemp(r, "X");
        PhoneImportResult result = r.Process(temp, "a.aac");

        Assert.False(result.Success);
        Assert.Null(result.SavedPath);
        Assert.Contains("変換できない形式", result.Message);
        Assert.False(File.Exists(temp));
        Assert.False(File.Exists(Path.Combine(Inbox, "a.wav")));
        Assert.Empty(_delivered);
    }

    [Fact]
    public void 取り込み先へ渡せない_保存はして失敗を返す()
    {
        _deliver = _ => throw new InvalidOperationException("モードがない");
        PhoneImportReceiver r = Create();
        PhoneImportResult result = r.Process(WriteTemp(r, "X"), "a.mp3");

        Assert.False(result.Success);
        Assert.NotNull(result.SavedPath);
        Assert.True(File.Exists(result.SavedPath));
        Assert.Contains("モードがない", result.Message);
    }

    [Fact]
    public void 処理_null_例外()
    {
        PhoneImportReceiver r = Create();
        Assert.Throws<ArgumentNullException>(() => r.Process(null!, "a"));
        Assert.Throws<ArgumentNullException>(() => r.Process("a", null!));
    }

    [Fact]
    public void 消す_nullやないファイルや消せない場所でも例外を出さない()
    {
        PhoneImportReceiver.TryDelete(null);
        PhoneImportReceiver.TryDelete(Path.Combine(_temp.Path, "none.txt"));
        PhoneImportReceiver.TryDelete(Path.Combine(_temp.Path, "no-dir", "x.txt")); // フォルダがない（IOException）
        string dir = Path.Combine(_temp.Path, "dir");
        Directory.CreateDirectory(dir);
        PhoneImportReceiver.TryDelete(dir); // フォルダを指定（UnauthorizedAccessException）
        Assert.True(Directory.Exists(dir));
    }
}
