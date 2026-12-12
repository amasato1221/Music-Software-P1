using MusicSoftware.Core.FileOpen;

namespace MusicSoftware.Core.Tests.FileOpen;

/// <summary>起動時の引数から開くファイルを取り出す（LaunchArguments）。</summary>
public sealed class LaunchArgumentsTests
{
    private static readonly string Base = Path.Combine(Path.GetTempPath(), "launch-base");

    [Fact]
    public void null_や空なら空()
    {
        Assert.Empty(LaunchArguments.GetFiles(null));
        Assert.Empty(LaunchArguments.GetFiles([]));
        Assert.Empty(LaunchArguments.GetFiles([null, "", "  "]));
    }

    [Fact]
    public void オプションは除いてファイルだけを絶対パスにする()
    {
        IReadOnlyList<string> files = LaunchArguments.GetFiles(
            ["--veloapp-install", "0.11.0", "-psn_0_12345", "曲.msproj", "\"引用.wav\""], Base);
        Assert.Equal(
            [Path.Combine(Base, "0.11.0"), Path.Combine(Base, "曲.msproj"), Path.Combine(Base, "引用.wav")],
            files);
    }

    [Fact]
    public void 同じファイルは1つにまとめる()
    {
        IReadOnlyList<string> files = LaunchArguments.GetFiles(["a.msproj", "A.MSPROJ", "b.msproj"], Base);
        Assert.Equal([Path.Combine(Base, "a.msproj"), Path.Combine(Base, "b.msproj")], files);
    }

    [Fact]
    public void 基準を省くと今のフォルダから絶対パスにする()
    {
        Assert.Equal([Path.GetFullPath("x.msproj")], LaunchArguments.GetFiles(["x.msproj"]));
    }

    [Fact]
    public void 引用符だけ_正しくないパスは除く()
    {
        Assert.Empty(LaunchArguments.GetFiles(["\"\"", "a\0b.msproj"], Base));
    }

    [Theory]
    [InlineData("--x", true)]
    [InlineData("-psn_0_1", true)]
    [InlineData("-p", false)]
    [InlineData("a.msproj", false)]
    public void IsOption_ダッシュ2つとpsnだけをオプションとみなす(string arg, bool expected) =>
        Assert.Equal(expected, LaunchArguments.IsOption(arg));

    [Fact]
    public void ToFullPath_空なら_null()
    {
        Assert.Null(LaunchArguments.ToFullPath(string.Empty, Base));
        Assert.Null(LaunchArguments.ToFullPath("a\0", null));
        Assert.Equal(Path.Combine(Base, "a"), LaunchArguments.ToFullPath("a", Base));
    }
}

/// <summary>画面の準備ができる前に届いたファイルの受け付け待ち（FileOpenQueue）。</summary>
public sealed class FileOpenQueueTests
{
    [Fact]
    public void つながる前はため_つないだらまとめて渡し_その後はすぐ渡す()
    {
        var queue = new FileOpenQueue();
        var opened = new List<string[]>();
        queue.Enqueue(["a.msproj"]);
        queue.Enqueue([]);
        queue.Enqueue(["b.wav", "c.wav"]);
        Assert.Equal(3, queue.PendingCount);

        queue.Attach(f => opened.Add(f.ToArray()));
        Assert.Equal(["a.msproj", "b.wav", "c.wav"], Assert.Single(opened));
        Assert.Equal(0, queue.PendingCount);

        queue.Enqueue(["d.wav"]);
        queue.Enqueue([]);
        Assert.Equal(2, opened.Count);
        Assert.Equal(["d.wav"], opened[1]);
    }

    [Fact]
    public void ためていなければつないでも渡さない()
    {
        var queue = new FileOpenQueue();
        int calls = 0;
        queue.Attach(_ => calls++);
        Assert.Equal(0, calls);
        Assert.Throws<ArgumentNullException>(() => queue.Attach(null!));
        Assert.Throws<ArgumentNullException>(() => queue.Enqueue(null!));
    }
}
