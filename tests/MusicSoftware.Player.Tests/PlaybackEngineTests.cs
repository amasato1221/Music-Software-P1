using MusicSoftware.Player.Playback;
using MusicSoftware.Player.Tests.Fakes;
using NAudio.Wave;

namespace MusicSoftware.Player.Tests;

/// <summary>PlaybackEngine のテスト（詳細設計書 4.2 の音の流れ）。</summary>
public class PlaybackEngineTests
{
    private readonly FakeAudioOutput _output = new();
    private readonly List<FakeDecoder> _decoders = new();
    private Func<string, FakeDecoder> _make = _ => new FakeDecoder();

    private PlaybackEngine Create() => new(_output, path =>
    {
        if (path == "bad")
        {
            throw new InvalidDataException("開けません");
        }

        FakeDecoder d = _make(path);
        _decoders.Add(d);
        return d;
    });

    private ISampleProvider LastSource => _output.Sources[^1].Source;

    [Fact]
    public void 作成_null_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new PlaybackEngine(null!, _ => new FakeDecoder()));
        Assert.Throws<ArgumentNullException>(() => new PlaybackEngine(_output, null!));
    }

    [Fact]
    public void 読み込み前_初期値()
    {
        using PlaybackEngine engine = Create();
        Assert.False(engine.IsLoaded);
        Assert.False(engine.IsPlaying);
        Assert.False(engine.HasEnded);
        Assert.Equal(TimeSpan.Zero, engine.Position);
        Assert.Equal(TimeSpan.Zero, engine.Duration);
        Assert.Equal(0, engine.SampleRate);
        engine.Position = TimeSpan.FromSeconds(1);   // 読み込み前は何もしない
        engine.Play();                               // 読み込み前は何もしない
        Assert.False(engine.IsPlaying);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void 読み込み_パスが空_例外(string? path) =>
        Assert.ThrowsAny<ArgumentException>(() => Create().Load(path!));

    [Fact]
    public void 読み込み_ミキサーに登録し長さが分かる()
    {
        using PlaybackEngine engine = Create();
        _make = _ => new FakeDecoder(44100, 2, 44100 * 3);
        engine.Load("a.mp3");
        Assert.True(engine.IsLoaded);
        Assert.Equal(TimeSpan.FromSeconds(3), engine.Duration);
        Assert.Equal(44100, engine.SampleRate);
        Assert.Equal(PlaybackEngine.SourceName, _output.Sources[0].Name);
        Assert.Equal(2, LastSource.WaveFormat.Channels);
    }

    [Fact]
    public void 読み込み_開けない_例外で未読み込み()
    {
        using PlaybackEngine engine = Create();
        Assert.Throws<InvalidDataException>(() => engine.Load("bad"));
        Assert.False(engine.IsLoaded);
        Assert.Empty(_output.Sources);
    }

    [Fact]
    public void 読み込み_ミキサーに入れられない_デコーダーを閉じて例外()
    {
        using PlaybackEngine engine = Create();
        _output.ThrowOnAdd = true;
        Assert.Throws<ArgumentException>(() => engine.Load("a.mp3"));
        Assert.True(_decoders[0].Disposed);
        Assert.False(engine.IsLoaded);
    }

    [Fact]
    public void 別の曲を読み込む_前の曲は閉じてミキサーから外す()
    {
        using PlaybackEngine engine = Create();
        engine.Load("a.mp3");
        engine.Play();
        engine.Load("b.mp3");
        Assert.True(_decoders[0].Disposed);
        Assert.True(_output.Sources[0].Handle.Disposed);
        Assert.False(engine.IsPlaying);
        Assert.Equal(2, _output.Sources.Count);
    }

    [Fact]
    public void 停止中と一時停止中は無音で全部埋める()
    {
        using PlaybackEngine engine = Create();
        engine.Load("a.mp3");
        var buffer = Enumerable.Repeat(9f, 100).ToArray();
        Assert.Equal(100, LastSource.Read(buffer));
        Assert.All(buffer, v => Assert.Equal(0f, v));

        engine.Play();
        engine.Pause();
        buffer[0] = 9f;
        LastSource.Read(buffer);
        Assert.Equal(0f, buffer[0]);
        Assert.Equal(TimeSpan.Zero, engine.Position);   // 読み進めていない
    }

    [Fact]
    public void 再生中_音量をかけて読む()
    {
        using PlaybackEngine engine = Create();
        engine.Load("a.mp3");
        engine.EqualizerEnabled = false;
        engine.Volume = 0.5f;
        engine.Play();
        var buffer = new float[4];
        LastSource.Read(buffer);
        Assert.Equal([0.25f, 0.5f, 0.25f, 0.5f], buffer);
        Assert.True(engine.IsPlaying);
    }

    [Theory]
    [InlineData(-1f, 0f)]
    [InlineData(2f, 1f)]
    [InlineData(0.3f, 0.3f)]
    public void 音量は0から1に丸める(float input, float expected)
    {
        using PlaybackEngine engine = Create();
        engine.Volume = input;
        Assert.Equal(expected, engine.Volume);
    }

    [Fact]
    public void 最後まで読む_残りを無音で埋め_次で終了を通知()
    {
        using PlaybackEngine engine = Create();
        _make = _ => new FakeDecoder(48000, 2, totalFrames: 3);
        engine.Load("a.mp3");
        engine.Play();
        int ended = 0;
        engine.PlaybackEnded += (_, _) => ended++;

        var buffer = Enumerable.Repeat(9f, 10).ToArray();
        Assert.Equal(10, LastSource.Read(buffer));
        Assert.Equal(0f, buffer[6]);   // 3フレーム=6サンプルの後は無音
        Assert.Equal(0, ended);

        LastSource.Read(buffer);
        Assert.Equal(1, ended);
        Assert.True(engine.HasEnded);
        Assert.False(engine.IsPlaying);

        engine.Play();   // もう一度再生すると終了状態は解除
        Assert.False(engine.HasEnded);
    }

    [Fact]
    public void スペクトラム用のサンプルを2048個ごとに通知()
    {
        using PlaybackEngine engine = Create();
        engine.Load("a.mp3");
        engine.EqualizerEnabled = false;
        engine.Play();
        var received = new List<float[]>();
        engine.SpectrumSamples += (_, s) => received.Add(s);
        LastSource.Read(new float[2048 * 2 + 10]);
        Assert.Single(received);
        Assert.Equal(PlaybackEngine.SpectrumBlockSize, received[0].Length);
        Assert.Equal(0.75f, received[0][0], 5);   // 左0.5・右1.0 の平均
    }

    [Fact]
    public void シーク_範囲に丸める_終了状態を解除()
    {
        using PlaybackEngine engine = Create();
        engine.Load("a.mp3");   // 1秒
        engine.Position = TimeSpan.FromSeconds(-3);
        Assert.Equal(TimeSpan.Zero, engine.Position);
        engine.Position = TimeSpan.FromSeconds(5);
        Assert.Equal(TimeSpan.FromSeconds(1), engine.Position);
        engine.Position = TimeSpan.FromSeconds(0.5);
        Assert.Equal(TimeSpan.FromSeconds(0.5), engine.Position);
    }

    [Fact]
    public void 停止_先頭へ戻す()
    {
        using PlaybackEngine engine = Create();
        engine.Load("a.mp3");
        engine.Play();
        engine.Position = TimeSpan.FromSeconds(0.5);
        engine.Stop();
        Assert.False(engine.IsPlaying);
        Assert.Equal(TimeSpan.Zero, engine.Position);
    }

    [Fact]
    public void 閉じる_ミキサーから外しデコーダーを閉じる_2回目も安全()
    {
        PlaybackEngine engine = Create();
        engine.Load("a.mp3");
        engine.Unload();
        engine.Dispose();
        Assert.True(_output.Sources[0].Handle.Disposed);
        Assert.True(_decoders[0].Disposed);
        Assert.False(engine.IsLoaded);
    }

    [Fact]
    public void 前の曲の段は無音_閉じたデコーダーを読まない()
    {
        using PlaybackEngine engine = Create();
        engine.Load("a.mp3");
        ISampleProvider old = LastSource;
        engine.Load("b.mp3");
        engine.Play();
        var buffer = Enumerable.Repeat(9f, 8).ToArray();
        Assert.Equal(8, old.Read(buffer));
        Assert.All(buffer, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void イコライザー_読み込み前の設定も反映()
    {
        using PlaybackEngine engine = Create();
        engine.SetEqualizerGain(3, 6);
        engine.EqualizerEnabled = false;
        engine.Load("a.mp3");
        Assert.Equal(6, engine.Equalizer!.GetGain(3));
        Assert.False(engine.Equalizer.Enabled);
        engine.SetEqualizerGain(3, -2);
        engine.EqualizerEnabled = true;
        Assert.Equal(-2, engine.Equalizer.GetGain(3));
        Assert.True(engine.Equalizer.Enabled);
        Assert.True(engine.EqualizerEnabled);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10)]
    public void イコライザー_バンドが範囲外_例外(int band) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Create().SetEqualizerGain(band, 0));

    [Fact]
    public void チャンネル3以上_左右だけ取り出す()
    {
        using PlaybackEngine engine = Create();
        _make = _ => new FakeDecoder(48000, 6, totalFrames: 100, value: 0.1f);
        engine.Load("a.mp3");
        engine.EqualizerEnabled = false;
        engine.Play();
        Assert.Equal(2, LastSource.WaveFormat.Channels);
        var buffer = new float[8];
        LastSource.Read(buffer);
        Assert.Equal(0.1f, buffer[0], 5);
        Assert.Equal(0.2f, buffer[1], 5);
        LastSource.Read(buffer);   // 2回目はバッファを使い回す
        Assert.Equal(0.2f, buffer[7], 5);
    }

    [Fact]
    public void 通知の購読者がいなくても動く()
    {
        using PlaybackEngine engine = Create();
        _make = _ => new FakeDecoder(48000, 2, totalFrames: 3000);
        engine.Load("a.mp3");
        engine.Play();
        LastSource.Read(new float[2048 * 2]);   // スペクトラム通知（購読者なし）
        LastSource.Read(new float[2048 * 2]);
        LastSource.Read(new float[16]);         // 終了通知（購読者なし）
        Assert.True(engine.HasEnded);
    }

    [Fact]
    public void キーと速度_丸め_読み込み前の設定も反映_シークでリセット()
    {
        using PlaybackEngine engine = Create();
        engine.PitchSemitones = 20;
        engine.Speed = 0.1;
        Assert.Equal(12, engine.PitchSemitones);
        Assert.Equal(0.5, engine.Speed);
        engine.Load("a.mp3");
        Assert.Equal(12, engine.SpeedPitch!.Semitones);
        Assert.Equal(0.5, engine.SpeedPitch.Speed);

        engine.PitchSemitones = -3;
        engine.Speed = 1.25;
        Assert.Equal(-3, engine.SpeedPitch.Semitones);
        Assert.Equal(1.25, engine.SpeedPitch.Speed);

        engine.EqualizerEnabled = false;
        engine.PitchSemitones = 0;
        engine.Speed = 1;
        engine.Play();
        engine.Position = TimeSpan.FromSeconds(0.5);   // シークしても続けて読める
        var buffer = new float[4];
        LastSource.Read(buffer);
        Assert.Equal(0.5f, buffer[0]);
        engine.Unload();
        Assert.Null(engine.SpeedPitch);
    }
}
