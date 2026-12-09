using Avalonia;
using MusicSoftware.Player.Avalonia.Controls;
using MusicSoftware.Player.Avalonia.Devices;
using MusicSoftware.Player.Chords;
using MusicSoftware.Player.Download;
using MusicSoftware.Player.Models;
using NAudio.Wave;

namespace MusicSoftware.Player.Avalonia.Tests;

/// <summary>タグの読み取り（TagLib#）。</summary>
public sealed class TagLibTagReaderTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "player-avalonia-tag-" + Guid.NewGuid().ToString("N"));

    public TagLibTagReaderTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Wav(string name)
    {
        string path = Path.Combine(_folder, name);
        using (var writer = new WaveFileWriter(path, new WaveFormat(8000, 16, 1)))
        {
            writer.Write(new byte[16000], 0, 16000);   // 1 秒
        }

        return path;
    }

    [Fact]
    public void タグがなければファイル名を題名にし_歌手とアルバムは空_表紙なし()
    {
        TrackInfo info = new TagLibTagReader().Read(Wav("無題の曲.wav"));
        Assert.Equal("無題の曲", info.Title);
        Assert.Equal("", info.Artist);
        Assert.Equal("", info.Album);
        Assert.Null(info.CoverImage);
        Assert.Equal(1, info.Duration.TotalSeconds, 1);
    }

    [Fact]
    public void タグがあれば題名_歌手_アルバム_表紙を読む_前後の空白は除く()
    {
        string path = Wav("tagged.wav");
        using (TagLib.File file = TagLib.File.Create(path))
        {
            file.Tag.Title = " 題名 ";
            file.Tag.Performers = [" 歌手 "];
            file.Tag.Album = " アルバム ";
            file.Tag.Pictures = [new TagLib.Picture(new TagLib.ByteVector(new byte[] { 1, 2, 3 }))];
            file.Save();
        }

        TrackInfo info = new TagLibTagReader().Read(path);
        Assert.Equal("題名", info.Title);
        Assert.Equal("歌手", info.Artist);
        Assert.Equal("アルバム", info.Album);
        Assert.Equal(new byte[] { 1, 2, 3 }, info.CoverImage);
    }

    [Fact]
    public void 歌手がなければアルバムの歌手を使う()
    {
        string path = Wav("albumartist.wav");
        using (TagLib.File file = TagLib.File.Create(path))
        {
            file.Tag.AlbumArtists = ["バンド"];
            file.Save();
        }

        Assert.Equal("バンド", new TagLibTagReader().Read(path).Artist);
    }
}

/// <summary>外部プログラムの実行（Windows は cmd、それ以外は sh で確かめる）。</summary>
public sealed class ProcessRunnerTests
{
    private static ProcessRequest Shell(string windows, string unix) => OperatingSystem.IsWindows()
        ? new ProcessRequest(Path.Combine(Environment.SystemDirectory, "cmd.exe"), ["/c", windows])
        : new ProcessRequest("/bin/sh", ["-c", unix]);

    [Fact]
    public async Task 出力とエラー出力を1行ずつ渡し_終了コードを返す()
    {
        var lines = new List<string>();
        int code = await new ProcessRunner().RunAsync(
            Shell("echo out& echo err 1>&2& exit /b 3", "echo out; echo err 1>&2; exit 3"),
            line => { lock (lines) { lines.Add(line.Trim()); } },
            CancellationToken.None);

        Assert.Equal(3, code);
        Assert.Contains("out", lines);   // 標準出力
        Assert.Contains("err", lines);   // エラー出力
    }

    [Fact]
    public async Task 中止したら子プロセスごと止めて例外()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ProcessRunner().RunAsync(
            Shell("ping -n 30 127.0.0.1 > nul", "sleep 30"), _ => { }, cancel.Token));
    }

    [Fact]
    public async Task 始める前に中止済み_引数がないときは例外()
    {
        var runner = new ProcessRunner();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.RunAsync(Shell("exit", "exit"), _ => { }, cancelled.Token));
        await Assert.ThrowsAsync<ArgumentNullException>(() => runner.RunAsync(null!, _ => { }, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => runner.RunAsync(Shell("exit", "exit"), null!, CancellationToken.None));
    }
}

/// <summary>コードの帯を実際に描く。</summary>
public sealed class ChordLaneRenderTests
{
    [Fact]
    public void 区間と再生位置を描く_狭い区間は文字を書かない_区間なしでも描ける() => Ui.Run(() =>
    {
        var lane = new ChordLaneView
        {
            Items = [new ChordLaneItem(0, 0.5, "Am7"), new ChordLaneItem(0.5, 0.51, "G"), new ChordLaneItem(0.51, 1, "F")],
            Progress = 0.3,
        };
        using var window = new TestWindow(lane, 400, 24);
        window.Render();
        Assert.Equal(3, lane.Items!.Count);
        Assert.Equal(0.3, lane.Progress);

        lane.Items = null;
        window.Render();
    });
}
