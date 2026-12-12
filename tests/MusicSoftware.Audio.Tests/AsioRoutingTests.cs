using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Platform;

namespace MusicSoftware.Audio.Tests;

/// <summary>ASIO の入力チャンネルの選び方と並べ替え（Issue #118 の ASIO 対応）。</summary>
public class AsioRoutingTests
{
    [Fact]
    public void 入力の選択肢_ステレオの組を先に_モノラルを後に_先頭が既定()
    {
        IReadOnlyList<AudioDeviceInfo> c = AsioRouting.InputChoices(new[] { "Mic 1", " ", "Line 3" });
        Assert.Equal(new[] { "asio-in:0+1", "asio-in:0", "asio-in:1", "asio-in:2" }, c.Select(x => x.Id));
        Assert.Equal("ASIO 入力 1+2（ステレオ）", c[0].Name);
        Assert.Equal("ASIO 入力 1：Mic 1", c[1].Name);
        Assert.Equal("ASIO 入力 2", c[2].Name);               // 名前が空白なら番号だけ
        Assert.Equal("ASIO 入力 3：Line 3", c[3].Name);
        Assert.Equal(new[] { true, false, false, false }, c.Select(x => x.IsDefault));
    }

    [Fact]
    public void 入力の選択肢_1チャンネルならモノラルだけ_なければ空()
    {
        IReadOnlyList<AudioDeviceInfo> one = AsioRouting.InputChoices(new[] { "In" });
        Assert.Single(one);
        Assert.Equal("asio-in:0", one[0].Id);
        Assert.True(one[0].IsDefault);
        Assert.Empty(AsioRouting.InputChoices(Array.Empty<string>()));
        Assert.Throws<ArgumentNullException>(() => AsioRouting.InputChoices(null!));
    }

    [Theory]
    [InlineData("asio-in:0+1", 4, 0, 2)]     // ステレオ
    [InlineData("asio-in:2+3", 4, 2, 2)]
    [InlineData("asio-in:3", 4, 3, 1)]       // モノラル
    [InlineData(null, 4, 0, 2)]              // null → 既定
    [InlineData("{wasapi-id}", 4, 0, 2)]     // WASAPI の ID → 既定
    [InlineData("asio-in:x", 4, 0, 2)]       // 数字でない
    [InlineData("asio-in:0+1+2", 4, 0, 2)]   // 3 つ以上
    [InlineData("asio-in:0+y", 4, 0, 2)]     // 2 つ目が数字でない
    [InlineData("asio-in:0+2", 4, 0, 2)]     // 隣り合っていない
    [InlineData("asio-in:-1", 4, 0, 2)]      // 負
    [InlineData("asio-in:3+4", 4, 0, 2)]     // 範囲外
    [InlineData("asio-in:4", 4, 0, 2)]       // 範囲外
    [InlineData("asio-in:9", 1, 0, 1)]       // 1 チャンネルの装置の既定はモノラル
    public void 入力のIDを読む(string? id, int channels, int first, int count)
    {
        Assert.Equal((first, count), AsioRouting.ParseInput(id, channels));
    }

    [Fact]
    public void 入力のIDを読む_チャンネル数が0は例外()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AsioRouting.ParseInput("asio-in:0", 0));
    }

    [Fact]
    public void 左右に分ける()
    {
        float[] l = new float[2], r = new float[2];
        AsioRouting.Deinterleave(new float[] { 1, 2, 3, 4 }, l, r);
        Assert.Equal(new float[] { 1, 3 }, l);
        Assert.Equal(new float[] { 2, 4 }, r);
        Assert.Throws<ArgumentException>(() => AsioRouting.Deinterleave(new float[3], new float[2], new float[2]));
    }

    [Fact]
    public void インターリーブに並べる_ステレオとモノラル()
    {
        float[] dst = new float[4];
        Assert.Equal(4, AsioRouting.Interleave(new float[] { 1, 3 }, new float[] { 2, 4 }, dst));
        Assert.Equal(new float[] { 1, 2, 3, 4 }, dst);
        float[] mono = new float[3];
        Assert.Equal(2, AsioRouting.Interleave(new float[] { 5, 6 }, ReadOnlySpan<float>.Empty, mono));
        Assert.Equal(new float[] { 5, 6, 0 }, mono);
        Assert.Throws<ArgumentException>(() => AsioRouting.Interleave(new float[2], new float[2], new float[3]));
    }

    [Theory]
    [InlineData(480, 48000, 10.0)]
    [InlineData(-5, 48000, 0.0)]     // 負は 0
    [InlineData(480, 0, 0.0)]        // サンプリング周波数 0 は 0
    public void フレーム数をミリ秒に(int frames, int rate, double expected)
    {
        Assert.Equal(expected, AsioRouting.FramesToMs(frames, rate), 6);
    }
}
