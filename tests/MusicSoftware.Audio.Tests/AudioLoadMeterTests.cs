using MusicSoftware.Audio.Mixing;
using NAudio.Wave;

namespace MusicSoftware.Audio.Tests;

/// <summary>AudioLoadMeter（音声処理の負荷と音切れの目安、Issue #189）と AudioMixer の計測のテスト。docs/tests/共通基盤_テスト仕様書.md 3.31。</summary>
public class AudioLoadMeterTests
{
    // 1 秒 = 1000 刻みにして、48000Hz の 480 フレーム（10ms）＝ 10 刻み
    private const long Freq = 1000;

    [Fact]
    public void 作成_負の刻みは例外_0は標準の刻み()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AudioLoadMeter(-1));
        var m = new AudioLoadMeter();
        m.Record(0, 480, 48000);
        Assert.Equal(0, m.Take().Load);
    }

    [Fact]
    public void 何もしていなければ負荷0_音切れ0()
        => Assert.Equal(new AudioLoadReading(0, 0), new AudioLoadMeter(Freq).Take());

    [Fact]
    public void 負荷は処理時間の合計を音の長さの合計で割る_読んだら消える()
    {
        var m = new AudioLoadMeter(Freq);
        m.Record(2, 480, 48000);   // 10 刻み中 2
        m.Record(4, 480, 48000);   // 10 刻み中 4
        AudioLoadReading r = m.Take();
        Assert.Equal(0.3, r.Load, 6);
        Assert.Equal(0, r.Dropouts);
        Assert.Equal(0, m.Take().Load);
    }

    [Theory]
    [InlineData(9, 0)]    // 音の長さより短い
    [InlineData(10, 1)]   // ちょうど（境界）は間に合わない
    [InlineData(15, 1)]
    public void 一回分が音の長さ以上かかったら音切れ(long elapsed, long expected)
    {
        var m = new AudioLoadMeter(Freq);
        m.Record(elapsed, 480, 48000);
        Assert.Equal(expected, m.Dropouts);
        Assert.Equal(expected, m.Take().Dropouts);
    }

    [Fact]
    public void 音切れの回数は読んでも消えない()
    {
        var m = new AudioLoadMeter(Freq);
        m.Record(20, 480, 48000);
        m.Take();
        m.Record(20, 480, 48000);
        Assert.Equal(2, m.Take().Dropouts);
    }

    [Theory]
    [InlineData(0, 48000)]
    [InlineData(-1, 48000)]
    [InlineData(480, 0)]
    public void フレーム数か周波数が0以下なら加えない(int frames, int rate)
    {
        var m = new AudioLoadMeter(Freq);
        m.Record(100, frames, rate);
        Assert.Equal(new AudioLoadReading(0, 0), m.Take());
    }

    [Fact]
    public void 負の時間は0_とても短い音でも長さは1刻み以上()
    {
        var m = new AudioLoadMeter(Freq);
        m.Record(-5, 1, 48000);    // 1 フレームは 0.02 刻み → 1 刻みとして数える
        AudioLoadReading r = m.Take();
        Assert.Equal(0, r.Load);
        Assert.Equal(0, r.Dropouts);
    }

    [Fact]
    public void ミキサーは読むたびにかかった時間と作ったフレーム数を加える()
    {
        var mixer = new AudioMixer();
        long now = 0;
        mixer.Timestamp = () => now += 3;   // 読む前後で 3 刻み進む
        var buffer = new float[960];        // 480 フレーム
        Assert.Equal(960, mixer.Read(buffer));
        AudioLoadReading r = mixer.Load.Take();
        Assert.True(r.Load > 0);
        Assert.Equal(0, r.Dropouts);        // 標準の刻み（とても細かい）では 3 刻みは 10ms より短い
    }
}
