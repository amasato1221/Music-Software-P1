using MusicSoftware.Core.Services;
using MusicSoftware.Recorder.Comping;
using MusicSoftware.Recorder.Recording;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Tests;

/// <summary>
/// 通常録音のメトロノーム・カウントイン・曲のテンポ合わせ（Issue #178）の ViewModel のテスト：
/// RecordingClickViewModel と、RecorderViewModel の録音の流れ。
/// </summary>
public class ViewModelClickTests : ViewModelTestBase
{
    /// <summary>メトロノームの音の名前（出力に足すときの名前）</summary>
    private const string SoundName = "録音のメトロノーム";

    /// <summary>1拍（48kHz、240BPM）</summary>
    private const int Beat = 12000;

    /// <summary>偽の出力の遅れ 10ms（48kHz）</summary>
    private const int Latency = 480;

    private static float[] Constant(int frames, float value, int channels = 2) => Enumerable.Repeat(value, frames * channels).ToArray();

    /// <summary>テンポを教える偽のシーケンサー</summary>
    private sealed class FakeTempo(SongTempo? tempo) : ISongTempoSource
    {
        public SongTempo? CurrentTempo => tempo;
    }

    /// <summary>240BPM 2拍子にして、録音画面を表示する。</summary>
    private RecorderViewModel CreateFast(bool metronome, int countIn)
    {
        RecorderViewModel vm = Create();
        vm.Click.Bpm = 240;
        vm.Click.BeatsPerBar = 2;
        vm.Click.CountInBars = countIn;
        vm.Click.MetronomeEnabled = metronome;
        vm.Activate();
        return vm;
    }

    // ── RecordingClickViewModel：設定 ──

    [Fact]
    public void 設定_作成_引数がnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new RecordingClickViewModel(null!));
    }

    [Fact]
    public void 設定_初期状態()
    {
        using RecorderViewModel vm = Create();
        RecordingClickViewModel c = vm.Click;
        Assert.False(c.MetronomeEnabled);
        Assert.Equal(0, c.CountInBars);
        Assert.Equal(120, c.Bpm);
        Assert.Equal(4, c.BeatsPerBar);
        Assert.True(c.CanEdit);
        Assert.False(c.IsSounding);
        Assert.Equal(new[] { 0, 1, 2 }, c.CountInOptions);
        Assert.Equal(new[] { 2, 3, 4, 5, 6, 7 }, c.BeatsPerBarOptions);
        Assert.Equal("テンポ 120・4拍子・カウントイン なし・メトロノーム オフ", c.SummaryText);
        Assert.False(c.MatchSongTempoCommand.CanExecute(null));   // シーケンサーにつながっていない
        Assert.False(vm.IsCountingIn);
    }

    [Fact]
    public void 設定_変えると知らせる_同じ値や範囲外は収める()
    {
        using RecorderViewModel vm = Create();
        RecordingClickViewModel c = vm.Click;
        var changed = new List<string?>();
        c.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        c.MetronomeEnabled = true;
        c.MetronomeEnabled = true;   // 同じ値は知らせない
        c.CountInBars = 9;
        c.Bpm = 10;
        c.BeatsPerBar = 1;
        c.Bpm = 40;                  // 同じ値（収めた後と同じ）は知らせない
        Assert.Equal(2, c.CountInBars);
        Assert.Equal(40, c.Bpm);
        Assert.Equal(2, c.BeatsPerBar);
        Assert.Equal(new[] { "MetronomeEnabled", "SummaryText", "CountInBars", "SummaryText", "Bpm", "SummaryText", "BeatsPerBar", "SummaryText" }, changed);
        Assert.Equal("テンポ 40・2拍子・カウントイン 2小節・メトロノーム オン", c.SummaryText);
    }

    [Fact]
    public void 設定_保存して次に開くと同じ_範囲外の保存値は収める()
    {
        using (RecorderViewModel vm = Create())
        {
            vm.Click.MetronomeEnabled = true;
            vm.Click.CountInBars = 1;
            vm.Click.Bpm = 90;
            vm.Click.BeatsPerBar = 3;
            vm.SaveState();
        }

        Assert.True(Env.Settings.Sections.ContainsKey(RecordingClickViewModel.SettingsSection));
        using (RecorderViewModel vm = Create())
        {
            Assert.True(vm.Click.MetronomeEnabled);
            Assert.Equal(1, vm.Click.CountInBars);
            Assert.Equal(90, vm.Click.Bpm);
            Assert.Equal(3, vm.Click.BeatsPerBar);
        }

        Env.Settings.Save(RecordingClickViewModel.SettingsSection, new RecordingClickSettings { Bpm = 999, CountInBars = -3, BeatsPerBar = 99 });
        using (RecorderViewModel vm = Create())
        {
            Assert.Equal(240, vm.Click.Bpm);
            Assert.Equal(0, vm.Click.CountInBars);
            Assert.Equal(7, vm.Click.BeatsPerBar);
        }
    }

    // ── 曲のテンポに合わせる ──

    [Theory]
    // シーケンサーにつながっている, 録音中でない → 押せる（複数条件網羅）
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void 曲のテンポ_押せるのはつながっていて録音中でないとき(bool connected, bool idle, bool expected)
    {
        if (connected)
        {
            Env.Context.SongTempo.Target = new FakeTempo(new SongTempo(100, 4, 4));
        }

        using RecorderViewModel vm = Create();
        vm.Activate();
        if (!idle)
        {
            vm.RecordCommand.Execute(null);
        }

        Assert.Equal(expected, vm.Click.MatchSongTempoCommand.CanExecute(null));
        Assert.Equal(idle, vm.Click.CanEdit);
    }

    [Fact]
    public void 曲のテンポ_合わせるとテンポと拍子が変わり知らせる()
    {
        Env.Context.SongTempo.Target = new FakeTempo(new SongTempo(97.5, 6, 8));
        using RecorderViewModel vm = Create();
        vm.Click.MatchSongTempoCommand.Execute(null);
        Assert.Equal(98, vm.Click.Bpm);
        Assert.Equal(3, vm.Click.BeatsPerBar);
        Assert.Equal("曲のテンポ 98 に合わせました。拍子は 3 拍にしました。", Env.Status.Messages[^1]);
    }

    [Fact]
    public void 曲のテンポ_読めなければ変えずに知らせる()
    {
        Env.Context.SongTempo.Target = new FakeTempo(null);
        using RecorderViewModel vm = Create();
        vm.Click.MatchSongTempoCommand.Execute(null);
        Assert.Equal(120, vm.Click.Bpm);
        Assert.Equal(4, vm.Click.BeatsPerBar);
        Assert.Equal(SongTempoMatcher.UnavailableMessage, Env.Status.Messages[^1]);
    }

    // ── メトロノームの音 ──

    [Theory]
    // メトロノーム, カウントイン → 鳴らすか, ずっと鳴るか（カウントインだけなら途中で無音）
    [InlineData(false, 0, false, false)]
    [InlineData(true, 0, true, true)]
    [InlineData(false, 1, true, false)]
    [InlineData(true, 1, true, true)]
    public void 音_録音の開始で鳴らす(bool metronome, int countIn, bool sounding, bool continuous)
    {
        using RecorderViewModel vm = CreateFast(metronome, countIn);
        vm.RecordCommand.Execute(null);
        Assert.Equal(sounding, Env.Output.Sources.ContainsKey(SoundName));
        Assert.Equal(sounding, vm.Click.IsSounding);
        if (!sounding)
        {
            return;
        }

        var click = (ClickSampleProvider)Env.Output.Sources[SoundName];
        Assert.Equal(48000, click.WaveFormat.SampleRate);

        // カウントイン（2拍）の後の 3 拍目の頭に音があるか
        var buffer = new float[Beat * 3];
        click.Read(buffer);
        bool soundAfter = buffer.Skip(Beat * 2).Take(100).Any(v => v != 0);
        Assert.Equal(continuous, soundAfter);
    }

    [Fact]
    public void 音_鳴らせなくても録音は続けて知らせる()
    {
        Env.Output.AddError = new InvalidOperationException("出力なし");
        using RecorderViewModel vm = CreateFast(true, 0);
        vm.RecordCommand.Execute(null);
        Assert.True(vm.IsRecording);
        Assert.False(vm.Click.IsSounding);
        Assert.Contains("メトロノームを鳴らせませんでした（録音は続けます）。", Env.Status.Messages);
        Assert.Contains(Env.Logger.Messages, m => m.StartsWith("WARN 録音のメトロノーム"));
    }

    [Fact]
    public void 音_引数がnull_例外()
    {
        using RecorderViewModel vm = Create();
        Assert.Throws<ArgumentNullException>(() => vm.Click.StartSound(null!, 48000));
        Assert.Throws<ArgumentNullException>(() => vm.Click.ResumeSound(null!, 48000));
    }

    [Theory]
    // メトロノーム → 再開で鳴らし直すか
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task 音_一時停止で止め_再開ではメトロノームがオンのときだけ鳴らし直す(bool metronome, bool expected)
    {
        using RecorderViewModel vm = CreateFast(metronome, 1);
        vm.RecordCommand.Execute(null);
        Env.Input.Raise(Constant(Beat * 2 + Latency, 0.9f));   // カウントインと遅れの分
        Assert.False(vm.IsCountingIn);

        vm.PauseCommand.Execute(null);
        Assert.False(Env.Output.Sources.ContainsKey(SoundName));
        vm.RecordCommand.Execute(null);   // 再開
        Assert.Equal("録音中", vm.StateText);
        Assert.Equal(expected, Env.Output.Sources.ContainsKey(SoundName));

        await vm.StopRecordingAsync();
        Assert.False(Env.Output.Sources.ContainsKey(SoundName));
    }

    [Fact]
    public void 音_画面を閉じると止まる()
    {
        RecorderViewModel vm = CreateFast(true, 0);
        vm.RecordCommand.Execute(null);
        vm.Dispose();
        Assert.False(Env.Output.Sources.ContainsKey(SoundName));
    }

    // ── カウントインと録音の流れ ──

    [Fact]
    public async Task 流れ_カウントインの表示_終わった瞬間から録る()
    {
        using RecorderViewModel vm = CreateFast(false, 1);
        vm.RecordCommand.Execute(null);
        Assert.True(vm.IsCountingIn);
        Assert.Equal("カウントイン 1-1", vm.StateText);
        Assert.False(vm.Click.CanEdit);
        Assert.False(vm.PauseCommand.CanExecute(null));   // カウントイン中は一時停止できない
        Assert.True(vm.StopCommand.CanExecute(null));
        Assert.StartsWith("カウントインのあと録音します: ", Env.Status.Messages[^1]);

        Env.Input.Raise(Constant(Beat / 2, 0.9f));
        Assert.Equal("カウントイン 1-1", vm.StateText);   // 同じ拍の間は変えない
        Env.Input.Raise(Constant(Beat / 2, 0.9f));
        Assert.Equal("カウントイン 1-2", vm.StateText);
        Env.Input.Raise(Constant(Beat, 0.9f));            // 2拍終わり（遅れの分はまだ捨てる）
        Assert.True(vm.IsCountingIn);
        Assert.Equal("カウントイン 1-2", vm.StateText);
        Assert.Equal("00:00:00", vm.ElapsedText);

        // 遅れの分の残りと、録音する 1 秒を一度に送る
        Env.Input.Raise(Constant(Latency, 0.9f).Concat(Constant(48000, 0.25f)).ToArray());
        Assert.False(vm.IsCountingIn);
        Assert.Equal("録音中", vm.StateText);
        Assert.True(vm.PauseCommand.CanExecute(null));
        Assert.Contains("録音を開始しました。", Env.Status.Messages);
        Assert.Equal("00:00:01", vm.ElapsedText);

        await vm.StopRecordingAsync();
        Assert.True(vm.Click.CanEdit);
        (float[] samples, _) = TestAudio.ReadWav(vm.CurrentFilePath!);
        Assert.Equal(48000 * 2, samples.Length);
        Assert.All(samples, v => Assert.Equal(0.25f, v, 0.001f));   // カウントインの音は入らない
        Assert.Single(vm.Recordings);
    }

    [Fact]
    public async Task 流れ_入力の遅れも捨てる分に入る()
    {
        Env.Input.Latency = TimeSpan.FromMilliseconds(5);
        using RecorderViewModel vm = CreateFast(true, 0);
        vm.RecordCommand.Execute(null);
        Assert.True(vm.IsCountingIn);
        Assert.Equal("録音中", vm.StateText);   // カウントインなしなら遅れの分を捨てる間も「録音中」
        Env.Input.Raise(Constant(Latency + 240 + 100, 0.25f));
        Assert.False(vm.IsCountingIn);
        await vm.StopRecordingAsync();
        Assert.Equal(100 * 2, TestAudio.ReadWav(vm.CurrentFilePath!).Samples.Length);
    }

    [Fact]
    public async Task 流れ_カウントインなしで遅れの分を何回かに分けて捨てる_表示は録音中のまま()
    {
        using RecorderViewModel vm = CreateFast(true, 0);
        vm.RecordCommand.Execute(null);
        Env.Input.Raise(Constant(Latency / 2, 0.9f));   // まだ遅れの分の途中
        Assert.True(vm.IsCountingIn);
        Assert.Equal("録音中", vm.StateText);
        Assert.False(vm.PauseCommand.CanExecute(null));
        Env.Input.Raise(Constant(Latency / 2 + 10, 0.25f));
        Assert.False(vm.IsCountingIn);
        await vm.StopRecordingAsync();
        Assert.Equal(10 * 2, TestAudio.ReadWav(vm.CurrentFilePath!).Samples.Length);
    }

    [Fact]
    public async Task 流れ_画面への知らせが止めた後に届いたら使わない()
    {
        using RecorderViewModel vm = CreateFast(false, 1);
        vm.RecordCommand.Execute(null);
        Env.Dispatcher.Hold = true;
        Env.Input.Raise(Constant(Beat, 0.9f));                      // 「1-2」の表示を待たせる
        Env.Input.Raise(Constant(Beat + Latency + 10, 0.25f));     // 「録音開始」の知らせを待たせる
        Env.Dispatcher.Hold = false;
        await vm.StopRecordingAsync();
        int messages = Env.Status.Messages.Count;

        Env.Dispatcher.RunPending();   // 止めた後に届く
        Assert.Equal("停止中", vm.StateText);
        Assert.Equal(messages, Env.Status.Messages.Count);   // 「録音を開始しました。」を出さない
    }

    [Fact]
    public async Task 流れ_音を使わなければ今までどおり押した瞬間から録る()
    {
        using RecorderViewModel vm = CreateFast(false, 0);
        vm.RecordCommand.Execute(null);
        Assert.False(vm.IsCountingIn);
        Assert.Equal("録音中", vm.StateText);
        Assert.StartsWith("録音を開始しました: ", Env.Status.Messages[^1]);
        Env.Input.Raise(Constant(100, 0.25f));
        await vm.StopRecordingAsync();
        Assert.Equal(100 * 2, TestAudio.ReadWav(vm.CurrentFilePath!).Samples.Length);
    }

    [Fact]
    public async Task 流れ_カウントイン中に止める_ファイルを残さない()
    {
        using RecorderViewModel vm = CreateFast(true, 2);
        vm.RecordCommand.Execute(null);
        string path = vm.CurrentFilePath!;
        Env.Input.Raise(Constant(Beat, 0.9f));
        await vm.StopRecordingAsync();

        Assert.Equal(RecordingState.Stopped, vm.State);
        Assert.False(vm.IsCountingIn);
        Assert.Equal("停止中", vm.StateText);
        Assert.False(File.Exists(path));
        Assert.Contains(path, Env.Files.Deleted);
        Assert.Empty(vm.Recordings);
        Assert.False(Env.Output.Sources.ContainsKey(SoundName));
        Assert.Equal("カウントイン中に止めたため、録音は残していません。", Env.Status.Messages[^1]);
    }

    [Fact]
    public async Task 流れ_カウントイン中に止めたファイルを消せない_記録して続ける()
    {
        Env.Files.DeleteError = new IOException("使用中");
        using RecorderViewModel vm = CreateFast(false, 1);
        vm.RecordCommand.Execute(null);
        await vm.StopRecordingAsync();
        Assert.Equal(RecordingState.Stopped, vm.State);
        Assert.Contains(Env.Logger.Messages, m => m.StartsWith("WARN カウントイン中に止めた録音ファイルを消せませんでした"));
        Assert.Equal("カウントイン中に止めたため、録音は残していません。", Env.Status.Messages[^1]);
    }

    [Fact]
    public async Task 流れ_カウントイン中のファイルがすでにない_消さない()
    {
        // 止める処理の途中（ファイルを閉じたとき）に消えたことにする
        Env.Files.WrapStream = s => new DeleteOnDisposeStream(s, ((FileStream)s).Name);
        using RecorderViewModel vm = CreateFast(false, 1);
        vm.RecordCommand.Execute(null);
        string path = vm.CurrentFilePath!;
        await vm.StopRecordingAsync();
        Assert.False(File.Exists(path));
        Assert.DoesNotContain(path, Env.Files.Deleted);
        Assert.Equal(RecordingState.Stopped, vm.State);
    }

    [Fact]
    public void 流れ_カウントイン中はキーの一時停止も効かない()
    {
        using RecorderViewModel vm = CreateFast(false, 1);
        vm.RecordCommand.Execute(null);
        vm.HandleKey(new MusicSoftware.Core.Modes.KeyInput("Space", true, false, false, false, false));
        Assert.True(vm.IsRecording);
        Assert.Equal("カウントイン中は一時停止できません。止めるときは停止を押してください。", Env.Status.Messages[^1]);
    }

    [Fact]
    public async Task 流れ_止めた後に届いた表示は使わない()
    {
        using RecorderViewModel vm = CreateFast(false, 1);
        vm.RecordCommand.Execute(null);
        await vm.StopRecordingAsync();
        Env.Input.Raise(Constant(Beat * 3, 0.9f));   // 止めた後のデータ
        Assert.Equal("停止中", vm.StateText);
    }

    /// <summary>閉じるときに、録音中のファイルを先に消してしまうストリーム（「すでにない」の再現）。</summary>
    private sealed class DeleteOnDisposeStream(Stream inner, string path) : Stream
    {
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => inner.SetLength(value);
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

        protected override void Dispose(bool disposing)
        {
            inner.Dispose();
            if (disposing && File.Exists(path))
            {
                File.Delete(path);
            }

            base.Dispose(disposing);
        }
    }
}
