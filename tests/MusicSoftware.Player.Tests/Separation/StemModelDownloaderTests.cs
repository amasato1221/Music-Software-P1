using System.Net;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>AI モデルの取得のテスト（通信は偽物）。</summary>
public class StemModelDownloaderTests
{
    private const string Url = "https://example.invalid/model.onnx";
    private static readonly byte[] BigEnough = new byte[StemModelInfo.MinBytes];

    private static string Part(SeparationFixture f) => f.ModelPath + ".part";

    [Fact]
    public async Task 取得して確かめてから本来の名前にする()
    {
        var f = new SeparationFixture { Http = new FakeHttpHandler((_, _) => FakeHttpHandler.Ok(BigEnough)) };
        var downloader = new StemModelDownloader(f.Deps);
        var progress = new List<(long Received, long? Total)>();

        Assert.False(downloader.IsInstalled);
        await downloader.DownloadAsync(Url, (r, t) => progress.Add((r, t)), CancellationToken.None);

        Assert.True(downloader.IsInstalled);
        Assert.Contains(SeparationFixture.ModelFolder, f.Directories);
        Assert.Equal(new[] { (Part(f), f.ModelPath) }, f.Moves);
        Assert.Equal(new[] { Part(f) }, f.OpenedModels);   // .part のうちにモデルとして開けるか確かめる
        Assert.Equal(StemModelInfo.MinBytes, f.Files[f.ModelPath].Length);
        Assert.Equal(StemModelInfo.MinBytes, progress[^1].Received);
        Assert.All(progress, p => Assert.Equal(StemModelInfo.MinBytes, p.Total));
        Assert.Equal(new Uri(Url), f.Http.Requests.Single());
    }

    [Fact]
    public async Task 全体の大きさが分からなくても取得でき進み具合なしでもよい()
    {
        var f = new SeparationFixture { Http = new FakeHttpHandler((_, _) => FakeHttpHandler.Ok(BigEnough, withLength: false)) };
        var progress = new List<long?>();

        await new StemModelDownloader(f.Deps).DownloadAsync(Url, (_, t) => progress.Add(t), CancellationToken.None);
        Assert.All(progress, Assert.Null);

        // 進み具合を受け取らない場合
        var g = new SeparationFixture { Http = new FakeHttpHandler((_, _) => FakeHttpHandler.Ok(BigEnough)) };
        await new StemModelDownloader(g.Deps).DownloadAsync(Url, null, CancellationToken.None);
        Assert.True(g.Files.ContainsKey(g.ModelPath));
    }

    [Fact]
    public async Task 通信に失敗したら書きかけを消して例外()
    {
        var f = new SeparationFixture { Http = new FakeHttpHandler((_, _) => new HttpResponseMessage(HttpStatusCode.NotFound)) };

        await Assert.ThrowsAsync<HttpRequestException>(() => new StemModelDownloader(f.Deps).DownloadAsync(Url, null, CancellationToken.None));

        Assert.Contains(Part(f), f.Deleted);
        Assert.Empty(f.Moves);
        Assert.False(f.Files.ContainsKey(f.ModelPath));
    }

    [Fact]
    public async Task 小さすぎるファイルは保存しない()
    {
        var f = new SeparationFixture { Http = new FakeHttpHandler((_, _) => FakeHttpHandler.Ok(new byte[100])) };

        var ex = await Assert.ThrowsAsync<InvalidDataException>(() => new StemModelDownloader(f.Deps).DownloadAsync(Url, null, CancellationToken.None));

        Assert.Contains("小さすぎます", ex.Message);
        Assert.Empty(f.OpenedModels);
        Assert.Empty(f.Moves);
        Assert.False(f.Files.ContainsKey(Part(f)));
    }

    [Fact]
    public async Task モデルとして開けなければ保存しない()
    {
        var f = new SeparationFixture
        {
            Http = new FakeHttpHandler((_, _) => FakeHttpHandler.Ok(BigEnough)),
            ModelFactory = _ => throw new InvalidDataException("形が違う"),
        };

        await Assert.ThrowsAsync<InvalidDataException>(() => new StemModelDownloader(f.Deps).DownloadAsync(Url, null, CancellationToken.None));

        Assert.Empty(f.Moves);
        Assert.Contains(Part(f), f.Deleted);
    }

    [Fact]
    public async Task 中止したら書きかけを消す()
    {
        var f = new SeparationFixture { Http = new FakeHttpHandler((_, _) => FakeHttpHandler.Ok(BigEnough)) };
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new StemModelDownloader(f.Deps).DownloadAsync(Url, null, cts.Token));

        Assert.Contains(Part(f), f.Deleted);
    }

    [Fact]
    public async Task 空の引数は受け付けない()
    {
        Assert.Throws<ArgumentNullException>(() => new StemModelDownloader(null!));
        await Assert.ThrowsAsync<ArgumentException>(() => new StemModelDownloader(new SeparationFixture().Deps).DownloadAsync(" ", null, CancellationToken.None));
    }

    [Fact]
    public void 取得先とモデルの情報()
    {
        Assert.StartsWith("https://huggingface.co/StemSplitio/htdemucs-onnx/", StemModelInfo.DownloadUrl);
        Assert.EndsWith(StemModelInfo.FileName, StemModelInfo.DownloadUrl);
        Assert.Equal(44100, StemModelInfo.SampleRate);
        Assert.Equal(4, StemModelInfo.StemCount);
        Assert.Equal(Path.Combine(SeparationFixture.ModelFolder, StemModelInfo.FileName), new SeparationFixture().Deps.ModelPath);
    }
}
