using MusicSoftware.Core.FileOpen;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Tests.Fakes;

namespace MusicSoftware.Core.Tests.FileOpen;

/// <summary>ファイルの種類の判定（FileKinds）と、ファイルを開くモードへの振り分け（FileOpenRouter）。</summary>
public sealed class FileOpenRouterTests
{
    private sealed class Target(string modeId, string extension, bool result = true) : IFileOpenTarget
    {
        public List<string[]> Calls { get; } = new();

        public string ModeId { get; } = modeId;

        public bool CanOpenFile(string path) => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase);

        public bool OpenFiles(IReadOnlyList<string> paths)
        {
            Calls.Add(paths.ToArray());
            return result;
        }
    }

    private sealed class Navigator : IModeNavigator
    {
        public List<string> Switched { get; } = new();

        public string CurrentModeId => Switched.LastOrDefault() ?? string.Empty;

        public void SwitchTo(string modeId) => Switched.Add(modeId);
    }

    private static readonly Func<string, bool> AllExist = _ => true;

    [Theory]
    [InlineData(null, false)]
    [InlineData(" ", false)]
    [InlineData(@"C:\曲\a.msproj", true)]
    [InlineData("a.MSPROJ", true)]
    [InlineData("a.wav", false)]
    [InlineData("msproj", false)]
    public void IsProject_拡張子で判定する(string? path, bool expected) => Assert.Equal(expected, FileKinds.IsProject(path));

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("a.wav", true)]
    [InlineData("a.MP3", true)]
    [InlineData("a.caf", true)]
    [InlineData("a.msproj", false)]
    [InlineData("noext", false)]
    public void IsAudio_拡張子で判定する(string? path, bool expected) => Assert.Equal(expected, FileKinds.IsAudio(path));

    [Fact]
    public void コンストラクタ_null_は受け付けない()
    {
        var nav = new Navigator();
        var status = new RecordingStatus();
        Assert.Throws<ArgumentNullException>(() => new FileOpenRouter(null!, nav, status));
        Assert.Throws<ArgumentNullException>(() => new FileOpenRouter([], null!, status));
        Assert.Throws<ArgumentNullException>(() => new FileOpenRouter([], nav, null!));
        Assert.Equal(0, new FileOpenRouter([], nav, status).TargetCount);
        Assert.Throws<ArgumentNullException>(() => new FileOpenRouter([], nav, status).Open(null!));
    }

    [Fact]
    public void 空なら何もしない()
    {
        var nav = new Navigator();
        var status = new RecordingStatus();
        FileOpenResult result = new FileOpenRouter([new Target("seq", ".msproj")], nav, status, AllExist).Open([]);
        Assert.Equal(new FileOpenResult(0, 0, 0, null), result);
        Assert.Empty(nav.Switched);
        Assert.Empty(status.Messages);
    }

    [Fact]
    public void 拡張子に合うモードで開いてそのモードへ切り替える()
    {
        var seq = new Target("seq", ".msproj");
        var player = new Target("player", ".wav");
        var nav = new Navigator();
        var status = new RecordingStatus();
        var router = new FileOpenRouter([seq, player], nav, status, AllExist);

        FileOpenResult result = router.Open(["a.wav", "b.msproj", "c.wav"]);

        // 同じモードのファイルはまとめて1回で渡す。切り替えは最初に開けたモード
        Assert.Equal(["a.wav", "c.wav"], Assert.Single(player.Calls));
        Assert.Equal(["b.msproj"], Assert.Single(seq.Calls));
        Assert.Equal(["player"], nav.Switched);
        Assert.Equal(new FileOpenResult(3, 0, 0, "player"), result);
        Assert.Empty(status.Messages);
    }

    [Fact]
    public void 先に並んだモードを優先する()
    {
        var first = new Target("first", ".wav");
        var second = new Target("second", ".wav");
        FileOpenResult result = new FileOpenRouter([first, second], new Navigator(), new RecordingStatus(), AllExist).Open(["a.wav"]);
        Assert.Single(first.Calls);
        Assert.Empty(second.Calls);
        Assert.Equal("first", result.ModeId);
    }

    [Fact]
    public void 開けなかったモードへは切り替えない()
    {
        var failing = new Target("seq", ".msproj", result: false);
        var player = new Target("player", ".wav");
        var nav = new Navigator();
        FileOpenResult result = new FileOpenRouter([failing, player], nav, new RecordingStatus(), AllExist).Open(["a.msproj", "b.wav"]);
        Assert.Equal(["player"], nav.Switched);
        Assert.Equal(new FileOpenResult(1, 0, 0, "player"), result);
    }

    [Fact]
    public void どれも開けなければ切り替えない()
    {
        var failing = new Target("seq", ".msproj", result: false);
        var nav = new Navigator();
        FileOpenResult result = new FileOpenRouter([failing], nav, new RecordingStatus(), AllExist).Open(["a.msproj"]);
        Assert.Empty(nav.Switched);
        Assert.Equal(new FileOpenResult(0, 0, 0, null), result);
    }

    [Fact]
    public void 見つからない_空のファイルは知らせる()
    {
        var seq = new Target("seq", ".msproj");
        var status = new RecordingStatus();
        var router = new FileOpenRouter([seq], new Navigator(), status, p => p != @"C:\無い.msproj");

        FileOpenResult result = router.Open([" ", @"C:\無い.msproj", "ok.msproj", null!]);

        Assert.Equal(new FileOpenResult(1, 3, 0, "seq"), result);
        Assert.Equal("ファイルが見つかりません：  ほか 2 件", Assert.Single(status.Messages));
    }

    [Fact]
    public void 開けない種類は知らせる()
    {
        var status = new RecordingStatus();
        FileOpenResult result = new FileOpenRouter([new Target("seq", ".msproj")], new Navigator(), status, AllExist).Open([Path.Combine("a", "メモ.txt")]);
        Assert.Equal(new FileOpenResult(0, 0, 1, null), result);
        Assert.Equal("このアプリでは開けない種類のファイルです：メモ.txt", Assert.Single(status.Messages));
    }

    [Fact]
    public void 既定ではファイルがあるかを本物で確かめる()
    {
        string path = Path.Combine(Path.GetTempPath(), $"open-{Guid.NewGuid():N}.msproj");
        File.WriteAllText(path, "{}");
        try
        {
            var seq = new Target("seq", ".msproj");
            FileOpenResult result = new FileOpenRouter([seq], new Navigator(), new RecordingStatus()).Open([path, path + ".none.msproj"]);
            Assert.Equal(new FileOpenResult(1, 1, 0, "seq"), result);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(1, 0, "ファイルが見つかりません：f0.msproj")]
    [InlineData(2, 0, "ファイルが見つかりません：f0.msproj ほか 1 件")]
    [InlineData(1, 1, "ファイルが見つかりません：f0.msproj")]
    [InlineData(0, 1, "このアプリでは開けない種類のファイルです：u0.txt")]
    [InlineData(0, 3, "このアプリでは開けない種類のファイルです：u0.txt ほか 2 件")]
    public void Describe_見つからないものを先に知らせる(int missing, int unsupported, string? expected)
    {
        string[] m = Enumerable.Range(0, missing).Select(i => $"f{i}.msproj").ToArray();
        string[] u = Enumerable.Range(0, unsupported).Select(i => $"u{i}.txt").ToArray();
        Assert.Equal(expected, FileOpenRouter.Describe(m, u));
    }
}
