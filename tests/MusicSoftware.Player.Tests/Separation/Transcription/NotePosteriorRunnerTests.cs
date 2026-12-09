using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Tests.Separation.Transcription;

public sealed class NotePosteriorRunnerTests
{
    [Fact]
    public void 決まりごとの値が_Basic_Pitch_と同じ()
    {
        Assert.Equal(43844, BasicPitch.WindowSamples);
        Assert.Equal(172, BasicPitch.WindowFrames);
        Assert.Equal(86, BasicPitch.FramesPerSecond);
        Assert.Equal(43844 - 7680, BasicPitch.HopSamples);
        // 1つ目の窓の中はずれを直さない。2つ目の窓からは窓ごとに約 10ms 戻す
        Assert.Equal(10 * 256 / 22050.0, BasicPitch.FrameToSeconds(10), 9);
        double offset = 256 / 22050.0 * (172 - 43844 / 256.0) + 0.0018;
        Assert.Equal(200 * 256 / 22050.0 - offset, BasicPitch.FrameToSeconds(200), 9);
    }

    [Theory]
    [InlineData(0, 1, 0)] // 足した無音だけでも1窓
    [InlineData(1, 1, 0)]
    [InlineData(22050, 1, 86)]
    [InlineData(36164 - 3840, 1, 126)] // 足した無音と合わせてちょうど1窓分の進み
    [InlineData(36164 - 3840 + 1, 2, 126)]
    public void 窓の数とフレーム数(int samples, int windows, int frames)
    {
        Assert.Equal(windows, NotePosteriorRunner.WindowCount(samples));
        Assert.Equal(frames, NotePosteriorRunner.FrameCount(samples));
    }

    [Fact]
    public void 窓をつなぎ_前後の重なりを捨てて元の長さにする()
    {
        // 3 秒の音（すべて 1）→ 窓ごとに 20～99 フレーム目が鳴る
        var audio = Enumerable.Repeat(1f, 22050 * 3).ToArray();
        var model = new FakeNoteModel();
        var reports = new List<double>();
        NotePosteriors result = NotePosteriorRunner.Run(model, audio, new BasicPitchReferenceTests.SyncProgress(reports.Add), CancellationToken.None);

        Assert.Equal(NotePosteriorRunner.WindowCount(audio.Length), model.Runs);
        Assert.Equal(NotePosteriorRunner.FrameCount(audio.Length), result.FrameCount);
        Assert.Equal([0.5, 1.0], reports);
        // 1つ目の窓の 20 フレーム目は、前の 15 フレームを捨てたので 5 フレーム目
        Assert.Equal(0f, result.Frames[4 * BasicPitch.PitchCount + 39]);
        Assert.Equal(0.9f, result.Frames[5 * BasicPitch.PitchCount + 39]);
        Assert.Equal(0.9f, result.Onsets[5 * BasicPitch.PitchCount + 39]);
        // 2つ目の窓の 20 フレーム目は 142＋5 フレーム目
        Assert.Equal(0.9f, result.Onsets[147 * BasicPitch.PitchCount + 39]);
    }

    [Fact]
    public void 進み具合を受け取らなくてもよい_無音なら何も鳴らない()
    {
        var model = new FakeNoteModel();
        NotePosteriors result = NotePosteriorRunner.Run(model, new float[1000], null, CancellationToken.None);
        Assert.Equal(1, model.Runs);
        Assert.All(result.Frames, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void 最後の窓が元の長さを超えたら捨てる()
    {
        // ちょうど 142 フレームで2つ目の窓が始まる長さ（2つ目の窓の分は 0 フレームしか残らない）
        int samples = 142 * 256 + 100;
        var model = new FakeNoteModel();
        NotePosteriors result = NotePosteriorRunner.Run(model, new float[samples], null, CancellationToken.None);
        Assert.Equal(NotePosteriorRunner.FrameCount(samples), result.FrameCount);
        Assert.Equal(NotePosteriorRunner.WindowCount(samples), model.Runs);
    }

    [Fact]
    public void 中止できる()
    {
        using var cancel = new CancellationTokenSource();
        var model = new FakeNoteModel { OnRun = _ => cancel.Cancel() };
        Assert.Throws<OperationCanceledException>(() => NotePosteriorRunner.Run(model, new float[22050 * 3], null, cancel.Token));
        Assert.Equal(1, model.Runs);
    }

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => NotePosteriorRunner.Run(null!, new float[1], null, CancellationToken.None));
        Assert.Throws<ArgumentOutOfRangeException>(() => NotePosteriorRunner.WindowCount(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NotePosteriors(-1, 88, [], []));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NotePosteriors(0, 0, [], []));
        Assert.Throws<ArgumentNullException>(() => new NotePosteriors(0, 88, null!, []));
        Assert.Throws<ArgumentNullException>(() => new NotePosteriors(0, 88, [], null!));
        Assert.Throws<ArgumentException>(() => new NotePosteriors(1, 88, new float[88], new float[1]));
        Assert.Throws<ArgumentException>(() => new NotePosteriors(1, 88, new float[1], new float[88]));
    }
}
