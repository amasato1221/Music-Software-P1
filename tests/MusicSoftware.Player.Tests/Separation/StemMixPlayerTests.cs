using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Playback;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Tests.Fakes;
using NAudio.Wave;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>分離したパートの同時再生と、ミュート・ソロ・音量の計算のテスト。</summary>
public class StemMixPlayerTests
{
    private sealed class Setup
    {
        public FakeAudioOutput Output { get; } = new();
        public Dictionary<string, Func<IAudioDecoder>> Files { get; } = new();
        public List<IAudioDecoder> Opened { get; } = new();

        public StemMixPlayer Create() => new(Output, path =>
        {
            IAudioDecoder d = Files[path]();
            Opened.Add(d);
            return d;
        });

        /// <summary>value を frames フレーム出すステレオ 44.1kHz のパート</summary>
        public void Add(string path, float value, int frames, int sampleRate = 44100, int channels = 2) =>
            Files[path] = () => new ArrayDecoder(Enumerable.Repeat(value, frames * channels).ToArray(), sampleRate, channels);

        public ISampleProvider Source => Output.Sources.Single().Source;
    }

    private static float[] Read(ISampleProvider source, int samples)
    {
        var buffer = new float[samples];
        Assert.Equal(samples, source.Read(buffer));   // 必ずバッファ全体を返す
        return buffer;
    }

    [Fact]
    public void 読み込むと共通ミキサーに登録し止まっている間は無音()
    {
        var s = new Setup();
        s.Add("a", 0.5f, 100);
        s.Add("b", 0.25f, 200);
        using StemMixPlayer player = s.Create();

        player.Load(["a", "b"]);

        Assert.True(player.IsLoaded);
        Assert.Equal(2, player.Count);
        Assert.Equal(StemMixPlayer.SourceName, s.Output.Sources.Single().Name);
        Assert.Equal(TimeSpan.FromSeconds(200.0 / 44100), player.Duration);   // いちばん長いパート
        Assert.Equal(44100, s.Source.WaveFormat.SampleRate);
        Assert.All(Read(s.Source, 8), v => Assert.Equal(0f, v));
        Assert.False(player.IsPlaying);
    }

    [Fact]
    public void 再生すると音量をかけて混ぜる()
    {
        var s = new Setup();
        s.Add("a", 0.5f, 100);
        s.Add("b", 0.25f, 100);
        using StemMixPlayer player = s.Create();
        player.Load(["a", "b"]);

        player.SetGain(1, 0.5f);
        player.Play();

        Assert.True(player.IsPlaying);
        Assert.All(Read(s.Source, 8), v => Assert.Equal(0.5f + 0.125f, v, 5));
        Assert.Equal(0.5f, player.GetGain(1));
    }

    [Fact]
    public void 音量は0から1に収め範囲外の番号は例外()
    {
        var s = new Setup();
        s.Add("a", 0.5f, 10);
        using StemMixPlayer player = s.Create();
        player.Load(["a"]);

        player.SetGain(0, 2f);
        Assert.Equal(1f, player.GetGain(0));
        player.SetGain(0, -1f);
        Assert.Equal(0f, player.GetGain(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => player.SetGain(1, 1f));
        Assert.Throws<ArgumentOutOfRangeException>(() => player.SetGain(-1, 1f));
    }

    [Fact]
    public void 最後まで再生したら止まって知らせ次の再生は先頭から()
    {
        var s = new Setup();
        s.Add("a", 0.5f, 4);
        s.Add("b", 0.5f, 2);
        using StemMixPlayer player = s.Create();
        player.Load(["a", "b"]);
        int ended = 0;
        player.PlaybackEnded += (_, _) => ended++;
        player.Play();

        float[] first = Read(s.Source, 16);
        Assert.Equal(1f, first[0], 5);     // 両方鳴る
        Assert.Equal(0.5f, first[5], 5);   // 短い方が終わった後
        Assert.Equal(0f, first[9]);        // 両方終わった後は 0
        Assert.Equal(0, ended);

        Read(s.Source, 16);                // もう何も読めない → 終わり
        Assert.Equal(1, ended);
        Assert.True(player.HasEnded);
        Assert.False(player.IsPlaying);

        player.Play();
        Assert.False(player.HasEnded);
        Assert.Equal(TimeSpan.Zero, player.Position);
        Assert.Equal(1f, Read(s.Source, 2)[0], 5);
    }

    [Fact]
    public void 位置は0から長さの間に収め短いパートは終わりに合わせる()
    {
        var s = new Setup();
        s.Add("a", 0.5f, 44100);
        s.Add("b", 0.5f, 22050);
        using StemMixPlayer player = s.Create();
        player.Load(["a", "b"]);

        player.Position = TimeSpan.FromSeconds(0.75);
        Assert.Equal(0.75, player.Position.TotalSeconds, 3);
        Assert.Equal(0.5, s.Opened[1].CurrentTime.TotalSeconds, 3);   // 短い方は終わり

        player.Position = TimeSpan.FromSeconds(-1);
        Assert.Equal(TimeSpan.Zero, player.Position);

        player.Position = TimeSpan.FromSeconds(9);
        Assert.Equal(1.0, player.Position.TotalSeconds, 3);
    }

    [Fact]
    public void 停止すると先頭へ戻り一時停止は位置を保つ()
    {
        var s = new Setup();
        s.Add("a", 0.5f, 44100);
        using StemMixPlayer player = s.Create();
        player.Load(["a"]);
        player.Play();
        Read(s.Source, 2000);

        player.Pause();
        Assert.False(player.IsPlaying);
        Assert.True(player.Position > TimeSpan.Zero);

        player.Stop();
        Assert.Equal(TimeSpan.Zero, player.Position);
        Assert.False(player.IsPlaying);
    }

    [Fact]
    public void 読み込む前の操作は何もしない()
    {
        using StemMixPlayer player = new Setup().Create();

        player.Play();
        player.Position = TimeSpan.FromSeconds(1);

        Assert.False(player.IsLoaded);
        Assert.False(player.IsPlaying);
        Assert.Equal(TimeSpan.Zero, player.Position);
        Assert.Equal(TimeSpan.Zero, player.Duration);
    }

    [Fact]
    public void 読み直すと前のものを閉じて登録も外す()
    {
        var s = new Setup();
        s.Add("a", 0.5f, 10);
        s.Add("b", 0.5f, 10);
        StemMixPlayer player = s.Create();
        player.Load(["a"]);
        var first = s.Output.Sources[0].Handle;

        player.Load(["b"]);

        Assert.True(first.Disposed);
        Assert.True(((ArrayDecoder)s.Opened[0]).Disposed);
        Assert.Equal(2, s.Output.Sources.Count);

        player.Dispose();
        Assert.True(s.Output.Sources[1].Handle.Disposed);
        Assert.True(((ArrayDecoder)s.Opened[1]).Disposed);
        Assert.False(player.IsLoaded);
    }

    [Theory]
    [InlineData(48000, 2)]   // 周波数が違う
    [InlineData(44100, 1)]   // チャンネル数が違う
    public void 形式がそろわなければ読み込まず開いたものを閉じる(int rate, int channels)
    {
        var s = new Setup();
        s.Add("a", 0.5f, 10);
        s.Add("b", 0.5f, 10, rate, channels);
        using StemMixPlayer player = s.Create();

        Assert.Throws<InvalidDataException>(() => player.Load(["a", "b"]));

        Assert.False(player.IsLoaded);
        Assert.All(s.Opened, d => Assert.True(((ArrayDecoder)d).Disposed));
        Assert.Empty(s.Output.Sources);
    }

    [Fact]
    public void 開けないファイルがあれば開いた分を閉じる()
    {
        var s = new Setup();
        s.Add("a", 0.5f, 10);
        s.Files["b"] = () => throw new FileNotFoundException("b");
        using StemMixPlayer player = s.Create();

        Assert.Throws<FileNotFoundException>(() => player.Load(["a", "b"]));
        Assert.True(((ArrayDecoder)s.Opened[0]).Disposed);
    }

    [Fact]
    public void 共通ミキサーに登録できなければ閉じる()
    {
        var s = new Setup();
        s.Add("a", 0.5f, 10);
        s.Output.ThrowOnAdd = true;
        using StemMixPlayer player = s.Create();

        Assert.Throws<ArgumentException>(() => player.Load(["a"]));
        Assert.False(player.IsLoaded);
        Assert.Equal(TimeSpan.Zero, player.Duration);
    }

    [Fact]
    public void 引数の誤り()
    {
        var s = new Setup();
        using StemMixPlayer player = s.Create();
        Assert.Throws<ArgumentNullException>(() => player.Load(null!));
        Assert.Throws<ArgumentException>(() => player.Load([]));
        Assert.Throws<ArgumentNullException>(() => new StemMixPlayer(null!, _ => null!));
        Assert.Throws<ArgumentNullException>(() => new StemMixPlayer(s.Output, null!));
    }

    // ───────────── ミュート・ソロ・音量（複数条件網羅） ─────────────

    [Theory]
    // muted, solo, anySolo → 期待（音量 0.8）
    [InlineData(false, false, false, 0.8f)]
    [InlineData(false, false, true, 0f)]    // ほかがソロ
    [InlineData(false, true, false, 0.8f)]  // （自分がソロなら anySolo は必ず true だが、組み合わせとして確認）
    [InlineData(false, true, true, 0.8f)]
    [InlineData(true, false, false, 0f)]
    [InlineData(true, false, true, 0f)]
    [InlineData(true, true, false, 0f)]
    [InlineData(true, true, true, 0f)]      // ミュートが優先
    public void 実際にかける音量(bool muted, bool solo, bool anySolo, float expected)
    {
        var channel = new StemChannelViewModel(StemKind.Vocals, "v.wav", () => { }) { Volume = 0.8, IsMuted = muted, IsSolo = solo };

        Assert.Equal(expected, channel.EffectiveGain(anySolo), 5);
    }

    [Fact]
    public void パートの操作が変わったときだけ知らせ音量は0から1に収める()
    {
        int changed = 0;
        var channel = new StemChannelViewModel(StemKind.Drums, "d.wav", () => changed++);

        Assert.Equal("ドラム", channel.Name);
        Assert.Equal("d.wav", channel.Path);
        Assert.Equal(StemKind.Drums, channel.Kind);

        channel.IsMuted = true;
        channel.IsMuted = true;   // 同じ値
        channel.IsSolo = true;
        channel.IsSolo = true;
        channel.Volume = 0.5;
        channel.Volume = 0.5;
        Assert.Equal(3, changed);

        channel.Volume = 5;
        Assert.Equal(1.0, channel.Volume);
        channel.Volume = -1;
        Assert.Equal(0.0, channel.Volume);
        Assert.Throws<ArgumentNullException>(() => new StemChannelViewModel(StemKind.Bass, "b", null!));
    }
}
