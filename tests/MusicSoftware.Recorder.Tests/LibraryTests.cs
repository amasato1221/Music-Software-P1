using MusicSoftware.Recorder.Library;

namespace MusicSoftware.Recorder.Tests;

/// <summary>RecordingLibrary のテスト。</summary>
public class LibraryTests : IDisposable
{
    private readonly TempDir _temp = new();
    private readonly FakeFileSystem _files = new();
    private readonly FakeRecycleBin _bin = new();

    public void Dispose() => _temp.Dispose();

    private RecordingLibrary Library(Func<string, TimeSpan?>? duration = null) =>
        new(_files, _bin, duration ?? (_ => TimeSpan.FromSeconds(83)), _temp.File("録音"));

    private string Touch(string name, DateTime? time = null)
    {
        Directory.CreateDirectory(_temp.File("録音"));
        string path = Path.Combine(_temp.File("録音"), name);
        File.WriteAllText(path, "x");
        File.SetLastWriteTime(path, time ?? DateTime.Now);
        return path;
    }

    [Fact]
    public void 作成_引数がnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new RecordingLibrary(null!, _bin, _ => null, "x"));
        Assert.Throws<ArgumentNullException>(() => new RecordingLibrary(_files, null!, _ => null, "x"));
        Assert.Throws<ArgumentNullException>(() => new RecordingLibrary(_files, _bin, null!, "x"));
    }

    [Fact]
    public void 新しいファイル名_日時から作り_フォルダも作る_同名があれば番号を付ける()
    {
        RecordingLibrary lib = Library();
        var now = new DateTime(2026, 12, 7, 10, 15, 0);
        string first = lib.CreateNewFilePath(now);
        Assert.Equal(Path.Combine(lib.Folder, "録音_20261207_101500.wav"), first);
        Assert.True(Directory.Exists(lib.Folder));
        File.WriteAllText(first, "x");
        Assert.EndsWith("録音_20261207_101500_2.wav", lib.CreateNewFilePath(now));
        File.WriteAllText(lib.CreateNewFilePath(now), "x");
        Assert.EndsWith("録音_20261207_101500_3.wav", lib.CreateNewFilePath(now));
    }

    [Fact]
    public void 一覧_フォルダがなければ空()
    {
        Assert.Empty(Library().GetRecordings());
    }

    [Fact]
    public void 一覧_WAVとMP3だけを新しい順_同じ時刻は名前順()
    {
        var t = new DateTime(2026, 1, 1, 12, 0, 0);
        Touch("古い.wav", t.AddHours(-1));
        Touch("b.MP3", t);
        Touch("a.wav", t);
        Touch("メモ.txt", t.AddHours(1));
        IReadOnlyList<RecordingInfo> list = Library().GetRecordings();
        Assert.Equal(new[] { "a.wav", "b.MP3", "古い.wav" }, list.Select(r => r.FileName));
        Assert.Equal(TimeSpan.FromSeconds(83), list[0].Duration);
        Assert.Equal(1, list[0].SizeBytes);
        Assert.Equal(t, list[0].Modified);
    }

    [Theory]
    [InlineData("新しい名前", "新しい名前.wav")]
    [InlineData("  新しい名前.WAV ", "新しい名前.wav")]   // 拡張子つきで入力しても二重にならない
    public void 名前の変更_拡張子はそのまま(string input, string expected)
    {
        string path = Touch("録音_1.wav");
        string result = Library().Rename(path, input);
        Assert.Equal(Path.Combine(_temp.File("録音"), expected), result);
        Assert.True(File.Exists(result));
        Assert.False(File.Exists(path));
    }

    [Theory]
    [InlineData(null, "入力してください")]
    [InlineData("   ", "入力してください")]
    [InlineData(".wav", "入力してください")]
    [InlineData("a?b", "使えません")]
    [InlineData("a\u0001b", "使えません")]
    public void 名前の変更_使えない名前_例外(string? input, string message)
    {
        string path = Touch("録音_1.wav");
        var ex = Assert.Throws<RecordingLibraryException>(() => Library().Rename(path, input));
        Assert.Contains(message, ex.Message);
    }

    [Fact]
    public void 名前の変更_同じ名前ならそのまま_同名のファイルがあれば例外()
    {
        string path = Touch("録音_1.wav");
        Touch("既存.wav");
        RecordingLibrary lib = Library();
        Assert.Equal(path, lib.Rename(path, "録音_1"));
        var ex = Assert.Throws<RecordingLibraryException>(() => lib.Rename(path, "既存"));
        Assert.Contains("同じ名前", ex.Message);
        Assert.Throws<ArgumentException>(() => lib.Rename(" ", "x"));
    }

    [Fact]
    public void 名前の変更_移動に失敗_例外()
    {
        _files.MoveError = new IOException("動かせない");
        Assert.Throws<IOException>(() => Library().Rename("相対.wav", "新"));
    }

    [Fact]
    public void 削除_ごみ箱へ移動する_空のパスは例外()
    {
        string path = Touch("消す.wav");
        RecordingLibrary lib = Library();
        lib.Delete(path);
        Assert.Equal(new[] { path }, _bin.Moved);
        Assert.Throws<ArgumentException>(() => lib.Delete(""));
    }

    [Fact]
    public void 重ならないパス_任意のフォルダと拡張子()
    {
        string path = Touch("曲.wav");
        Assert.Equal(Path.Combine(_temp.File("録音"), "曲.mp3"), Library().MakeUniquePath(_temp.File("録音"), "曲", ".mp3"));
        Assert.Equal(Path.Combine(_temp.File("録音"), "曲_2.wav"), Library().MakeUniquePath(_temp.File("録音"), "曲", ".wav"));
        Assert.True(File.Exists(path));
    }
}
