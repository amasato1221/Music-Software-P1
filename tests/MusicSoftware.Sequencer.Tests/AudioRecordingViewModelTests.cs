using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Recording;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>保存先（AudioRecordingPaths）のテスト。</summary>
public sealed class AudioRecordingPathsTests
{
    private static readonly DateTime Now = new(2026, 12, 11, 9, 5, 7);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void 未保存の曲は既定のフォルダ(string? project)
    {
        string path = AudioRecordingPaths.Plan(project, "/既定", Now, _ => false);
        Assert.Equal(Path.Combine("/既定", "録音_20261211_090507.wav"), path);
    }

    [Fact]
    public void 保存済みの曲は曲名_素材の録音フォルダ()
    {
        string project = Path.Combine(Path.GetTempPath(), "曲", "私の歌.msproj");
        string expected = Path.Combine(Path.GetTempPath(), "曲", "私の歌_素材", "録音");
        Assert.Equal(expected, AudioRecordingPaths.Folder(project, "/既定"));
        Assert.Equal(Path.Combine(expected, "録音_20261211_090507.wav"), AudioRecordingPaths.Plan(project, "/既定", Now, _ => false));
    }

    [Fact]
    public void 同じ名前があれば番号を付ける()
    {
        var existing = new HashSet<string>
        {
            Path.Combine("/既定", "録音_20261211_090507.wav"),
            Path.Combine("/既定", "録音_20261211_090507_2.wav"),
        };
        Assert.Equal(Path.Combine("/既定", "録音_20261211_090507_3.wav"), AudioRecordingPaths.Plan(null, "/既定", Now, existing.Contains));
    }

    [Fact]
    public void ルートの曲は既定のフォルダの下の素材フォルダ()
    {
        string root = Path.GetPathRoot(Path.GetTempPath())!;
        Assert.Equal(Path.Combine("/既定", "_素材", "録音"), AudioRecordingPaths.Folder(root, "/既定"));
    }

    [Fact]
    public void 引数を確かめる()
    {
        Assert.Throws<ArgumentException>(() => AudioRecordingPaths.Folder(null, " "));
        Assert.Throws<ArgumentNullException>(() => AudioRecordingPaths.Folder(null, null!));
        Assert.Throws<ArgumentNullException>(() => AudioRecordingPaths.Plan(null, "/既定", Now, null!));
    }
}

/// <summary>
/// AudioRecordingViewModel（録音待ち・入力デバイス・録った音をクリップとして置く、Issue #115）のテスト。
/// 48000Hz・テンポ 120 なので、入力 1 フレーム＝0.02 ティック（50 フレーム＝1 ティック）。
/// </summary>
public sealed class AudioRecordingViewModelTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 11, 9, 0, 0);
    private readonly TestEnvironment _env = new();
    private readonly TempDir _dir = new();
    private readonly SequencerSettings _settings = new();
    private readonly SequencerDocument _doc = new();
    private readonly TransportClock _clock = new();
    private readonly SequencerTrack _audio = new() { Name = "歌", Kind = TrackKind.Audio };
    private readonly SequencerTrack _midi;
    private readonly List<TrackViewModel> _rows = new();
    private long _position;
    private int _stopRequests;
    private AudioRecordingViewModel? _vm;

    public AudioRecordingViewModelTests()
    {
        _midi = _doc.Project.Tracks[0];
        _doc.Project.Tracks.Add(_audio);
        for (int i = 0; i < _doc.Project.Tracks.Count; i++)
        {
            _rows.Add(new TrackViewModel(_doc.Project.Tracks[i], i + 1, _doc.History));
        }
    }

    private AudioRecordingViewModel Vm
    {
        get
        {
            if (_vm is null)
            {
                _vm = new AudioRecordingViewModel(_env.CreateContext(), _settings, _doc, _clock, () => _position, () => new AudioClipLibrary(), () =>
                {
                    _stopRequests++;
                    _vm!.Finish();
                }, now: () => Now, defaultFolder: _dir.Path);
                _vm.AttachRows(_rows);
            }

            return _vm;
        }
    }

    private TrackViewModel AudioRow => _rows[1];

    private TrackViewModel MidiRow => _rows[0];

    /// <summary>画面の行から録音待ちにする（つなぐために先に作る）。</summary>
    private void Arm()
    {
        _ = Vm;
        AudioRow.IsArmed = true;
    }

    public void Dispose()
    {
        _vm?.Dispose();
        _dir.Dispose();
    }

    /// <summary>位置を進めてから、その分の入力を渡す（frames フレーム、値は value）。</summary>
    private void Feed(int frames, float value = 0.25f, int channels = 1)
    {
        _position += (long)Math.Round(frames * _clock.TicksPerSample);
        _env.Input.Raise(Enumerable.Repeat(value, frames * channels).ToArray());
    }

    [Fact]
    public void 作成時の値_範囲外の遅れの補正は丸める()
    {
        _settings.AudioRecordLatencyMs = 900;
        Assert.Equal(500, Vm.LatencyMs);
        Assert.False(Vm.Stereo);
        Assert.Null(Vm.ArmedTrack);
        Assert.False(Vm.IsRecording);
        Assert.Equal(0, Vm.InputLevel);
        AudioInputChoice d = Assert.Single(Vm.Devices);
        Assert.Equal("既定のデバイス", d.ToString());
        Assert.Same(d, Vm.SelectedDevice);
    }

    [Fact]
    public void 引数を確かめる()
    {
        var c = _env.CreateContext();
        Assert.Throws<ArgumentNullException>(() => new AudioRecordingViewModel(null!, _settings, _doc, _clock, () => 0, () => new AudioClipLibrary(), () => { }));
        Assert.Throws<ArgumentNullException>(() => new AudioRecordingViewModel(c, null!, _doc, _clock, () => 0, () => new AudioClipLibrary(), () => { }));
        Assert.Throws<ArgumentNullException>(() => new AudioRecordingViewModel(c, _settings, null!, _clock, () => 0, () => new AudioClipLibrary(), () => { }));
        Assert.Throws<ArgumentNullException>(() => new AudioRecordingViewModel(c, _settings, _doc, null!, () => 0, () => new AudioClipLibrary(), () => { }));
        Assert.Throws<ArgumentNullException>(() => new AudioRecordingViewModel(c, _settings, _doc, _clock, null!, () => new AudioClipLibrary(), () => { }));
        Assert.Throws<ArgumentNullException>(() => new AudioRecordingViewModel(c, _settings, _doc, _clock, () => 0, null!, () => { }));
        Assert.Throws<ArgumentNullException>(() => new AudioRecordingViewModel(c, _settings, _doc, _clock, () => 0, () => new AudioClipLibrary(), null!));
        Assert.Throws<ArgumentNullException>(() => Vm.AttachRows(null!));
        Assert.Throws<ArgumentNullException>(() => Vm.SetArmed(null!, true));

        // 既定の保存先・日時・録音の部品でも作れる
        using var defaults = new AudioRecordingViewModel(c, _settings, _doc, _clock, () => 0, () => new AudioClipLibrary(), () => { });
        Assert.False(defaults.IsRecording);
    }

    [Fact]
    public void 設定の値を変えると保存する()
    {
        var changed = new List<string?>();
        Vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Vm.Stereo = true;
        Vm.Stereo = true;   // 同じ値は知らせない
        Assert.True(_settings.AudioRecordStereo);
        Vm.LatencyMs = -5;
        Assert.Equal(0, _settings.AudioRecordLatencyMs);
        Vm.LatencyMs = 120;
        Assert.Equal(120, _settings.AudioRecordLatencyMs);
        Vm.LatencyMs = 120;   // 同じ値でも表示はし直す
        Assert.Equal(new[] { "Stereo", "LatencyMs", "LatencyMs", "LatencyMs" }, changed);

        var other = new AudioInputChoice("mic", "マイク");
        Vm.SelectedDevice = other;
        Assert.Equal("mic", _settings.AudioInputDeviceId);
        Vm.SelectedDevice = null;   // 選択が外れても前の値のまま
        Assert.Same(other, Vm.SelectedDevice);
    }

    [Fact]
    public void デバイスの一覧_保存したデバイスがあれば選び_なければ既定_取れなければ既定だけ()
    {
        _env.Input.Devices.Add(new AudioDeviceInfo("a", "マイクA", true));
        _env.Input.Devices.Add(new AudioDeviceInfo("b", "ラインB", false));
        _settings.AudioInputDeviceId = "b";
        Vm.RefreshDevicesCommand.Execute(null);
        Assert.Equal(new[] { "既定のデバイス", "マイクA", "ラインB" }, Vm.Devices.Select(d => d.Name));
        Assert.Equal("b", Vm.SelectedDevice!.Id);

        _settings.AudioInputDeviceId = "なくなった";
        Vm.RefreshDevices();
        Assert.Null(Vm.SelectedDevice!.Id);
        Assert.Null(_settings.AudioInputDeviceId);

        _env.Input.DevicesError = new InvalidOperationException("ドライバーなし");
        Vm.RefreshDevices();
        Assert.Single(Vm.Devices);
        Assert.Contains(_env.Logger.Lines, e => e.Contains("録音デバイスの一覧"));
    }

    [Fact]
    public void 録音待ち_音声トラックだけ1つ_別のトラックにすると前は外れる_外せる()
    {
        _ = Vm;
        MidiRow.IsArmed = true;
        Assert.False(MidiRow.IsArmed);
        Assert.Null(Vm.ArmedTrack);
        Assert.Contains("音声トラックだけ", _env.Status.Messages[^1]);

        Arm();
        Assert.True(AudioRow.IsArmed);
        Assert.Same(_audio, Vm.ArmedTrack);
        Assert.False(Vm.SetArmed(_audio, true));   // 同じ状態

        var second = new SequencerTrack { Name = "ギター", Kind = TrackKind.Audio };
        _doc.Project.Tracks.Add(second);
        _rows.Add(new TrackViewModel(second, 3, _doc.History));
        Vm.AttachRows(_rows);
        _rows[2].IsArmed = true;
        Assert.Same(second, Vm.ArmedTrack);
        Assert.False(AudioRow.IsArmed);

        Assert.False(Vm.SetArmed(_audio, false));   // 録音待ちでないトラックを外しても変わらない
        Assert.Same(second, Vm.ArmedTrack);
        _rows[2].IsArmed = false;
        Assert.Null(Vm.ArmedTrack);
        _rows[2].IsArmed = false;   // 同じ値は頼まない
    }

    [Fact]
    public void つながっていない行は録音待ちにならない()
    {
        var row = new TrackViewModel(_audio, 1, _doc.History);
        row.IsArmed = true;
        Assert.False(row.IsArmed);
    }

    [Fact]
    public void 録音待ちのトラックが曲からなくなったら外れる()
    {
        Arm();
        _doc.Project.Tracks.Remove(_audio);
        Vm.AttachRows(_rows.Take(1).ToList());
        Assert.Null(Vm.ArmedTrack);
    }

    [Fact]
    public void 録音待ちがなければ始めない()
    {
        Assert.False(Vm.Start(0, null));
        Assert.Contains("録音待ちの音声トラックがありません", _env.Status.Messages[^1]);
        Assert.Empty(_env.Input.Starts);

        Arm();
        _doc.Project.Tracks.Remove(_audio);   // 行をつなぎ直す前に消えた場合
        Assert.False(Vm.Start(0, null));
    }

    [Fact]
    public void 録って止めると録り始めた位置にクリップを置き_元に戻せる_ファイルは曲がなければ既定のフォルダ()
    {
        _settings.AudioInputDeviceId = "mic";
        Arm();
        _position = 960;
        Assert.True(Vm.Start(960, null));
        Assert.True(Vm.IsRecording);
        var (deviceId, format) = Assert.Single(_env.Input.Starts);
        Assert.Equal("mic", deviceId);
        Assert.Equal((48000, 1, WaveFormatEncoding.IeeeFloat), (format.SampleRate, format.Channels, format.Encoding));
        Assert.False(Vm.SetArmed(_audio, false));   // 録音中は変えられない
        Assert.Contains("録音中は", _env.Status.Messages[^1]);

        Feed(4800, 0.5f);   // 0.1 秒
        Vm.RefreshLevel();
        Assert.Equal(0.5, Vm.InputLevel, 3);
        Feed(4800);
        AudioClipRegion clip = Vm.Finish()!;
        Assert.False(Vm.IsRecording);
        Assert.Equal(0, Vm.InputLevel);
        Assert.Equal(1, _env.Input.StopCount);
        Assert.Equal(0, _env.Input.DataSubscribers);
        Assert.Same(clip, Assert.Single(_audio.Clips));
        Assert.Equal(960, clip.StartTick);
        Assert.Equal(0.2, clip.DurationSeconds, 3);
        Assert.Equal(Path.Combine(_dir.Path, "録音_20261211_090000.wav"), clip.FilePath);
        Assert.True(File.Exists(clip.FilePath));
        Assert.Equal("音声の録音", _doc.History.UndoName);
        Assert.Contains("0.2 秒を録音し、「歌」に置きました。", _env.Status.Messages[^1]);

        _doc.History.Undo();
        Assert.Empty(_audio.Clips);
        Assert.True(File.Exists(clip.FilePath));   // 元に戻してもファイルは残す
        Assert.Null(Vm.Finish());   // 録音中でなければ何もしない
    }

    [Fact]
    public void ステレオで録る_保存済みの曲は素材フォルダ_レベルは録音中だけ更新()
    {
        string project = _dir.File("曲.msproj");
        _doc.Load(_doc.Project, project);
        Vm.Stereo = true;
        Vm.RefreshLevel();
        Assert.Equal(0, Vm.InputLevel);
        Arm();
        Assert.True(Vm.Start(0, null));
        Assert.Equal(2, _env.Input.Starts[^1].Format.Channels);
        Feed(4800, 0.1f, channels: 2);
        AudioClipRegion clip = Vm.Finish()!;
        Assert.Equal(Path.Combine(_dir.Path, "曲_素材", "録音", "録音_20261211_090000.wav"), clip.FilePath);
        using var reader = new WaveFileReader(clip.FilePath);
        Assert.Equal(2, reader.WaveFormat.Channels);
    }

    [Fact]
    public void ループ範囲の終わりまで録ると自動で止めて置く()
    {
        Arm();
        _position = -1920;   // カウントイン
        Assert.True(Vm.Start(0, 96));   // 96 ティック＝4800 フレーム
        Feed(96000);   // カウントインの分（-1920 → 0）は捨てる
        Assert.True(Vm.IsRecording);
        Feed(2400);
        Feed(4800);   // ここで終わりに届く
        Assert.Equal(1, _stopRequests);
        Assert.False(Vm.IsRecording);
        AudioClipRegion clip = Assert.Single(_audio.Clips);
        Assert.Equal(0.1, clip.DurationSeconds, 3);
    }

    [Fact]
    public void 入力が止まったら止める_異常終了はログに残す()
    {
        Arm();
        Assert.True(Vm.Start(0, null));
        Feed(4800);
        _env.Input.RaiseStopped(new IOException("抜けた"));
        Assert.Equal(1, _stopRequests);
        Assert.False(Vm.IsRecording);
        Assert.Single(_audio.Clips);
        Assert.Contains(_env.Logger.Lines, e => e.Contains("録音中に入力が止まりました"));

        // 正常に止まった場合（例外なし）も止める
        int logs = _env.Logger.Lines.Count;
        Assert.True(Vm.Start(0, null));
        _env.Input.RaiseStopped(null);
        Assert.Equal(2, _stopRequests);
        Assert.Equal(logs, _env.Logger.Lines.Count);
    }

    [Fact]
    public void 録音していないときの停止の頼みは無視する()
    {
        Arm();
        Assert.True(Vm.Start(0, null));
        _env.Input.RaiseStopped(null);
        Assert.Equal(1, _stopRequests);
        Assert.Contains("録音した音がありません", _env.Status.Messages[^1]);   // 開始位置まで行かずに止まった
        _env.Input.RaiseStopped(null);   // もう購読していない
        Assert.Equal(1, _stopRequests);
    }

    [Fact]
    public void デバイスを開けなければ始めない()
    {
        Arm();
        _env.Input.StartError = new InvalidOperationException("使用中");
        Assert.False(Vm.Start(0, null));
        Assert.False(Vm.IsRecording);
        Assert.Contains("録音デバイスを開けませんでした", _env.Status.Messages[^1]);
    }

    [Fact]
    public void ほかのモードが同じ形式で開いている入力はそのまま使い_閉じない()
    {
        Arm();
        _env.Input.OpenByOther(WaveFormat.CreateIeeeFloatWaveFormat(48000, 1));
        Assert.True(Vm.Start(0, null));
        Assert.Empty(_env.Input.Starts);
        Vm.Finish();
        Assert.Equal(0, _env.Input.StopCount);
        Assert.True(_env.Input.IsRunning);
    }

    [Theory]
    [InlineData(44100, 1)]   // 周波数が違う
    [InlineData(48000, 2)]   // チャンネル数が違う
    public void ほかのモードが違う形式で開いている入力は開き直す(int rate, int channels)
    {
        Arm();
        _env.Input.OpenByOther(WaveFormat.CreateIeeeFloatWaveFormat(rate, channels));
        Assert.True(Vm.Start(0, null));
        Assert.Equal(1, _env.Input.StopCount);
        Assert.Single(_env.Input.Starts);
    }

    [Fact]
    public void 動いているが形式の分からない入力も開き直す()
    {
        Arm();
        _env.Input.OpenByOther(WaveFormat.CreateIeeeFloatWaveFormat(48000, 1));
        _env.Input.CurrentFormat = null;
        Assert.True(Vm.Start(0, null));
        Assert.Single(_env.Input.Starts);
    }

    [Fact]
    public void デバイスが別の周波数で開いたらその周波数で録る()
    {
        Arm();
        _env.Input.ForcedFormat = WaveFormat.CreateIeeeFloatWaveFormat(44100, 1);
        Assert.True(Vm.Start(0, null));
        _position += 96;
        _env.Input.Raise(new float[4410]);
        AudioClipRegion clip = Vm.Finish()!;
        using var reader = new WaveFileReader(clip.FilePath);
        Assert.Equal(44100, reader.WaveFormat.SampleRate);
    }

    [Fact]
    public void ファイルを作れなければ始めず_開いた入力を閉じる()
    {
        Arm();
        var vm = new AudioRecordingViewModel(_env.CreateContext(), _settings, _doc, _clock, () => 0, () => new AudioClipLibrary(), () => { },
            new AudioTrackRecorder(_ => throw new UnauthorizedAccessException("書けない"), _ => { }), () => Now, _dir.Path);
        vm.AttachRows(_rows);
        Assert.True(vm.SetArmed(_audio, true));
        Assert.False(vm.Start(0, null));
        Assert.False(vm.IsRecording);
        Assert.Equal(1, _env.Input.StopCount);
        Assert.Contains("録音のファイルを作れませんでした", _env.Status.Messages[^1]);
    }

    [Fact]
    public void 二重には始めない()
    {
        Arm();
        Assert.True(Vm.Start(0, null));
        Assert.False(Vm.Start(0, null));
        Assert.Single(_env.Input.Starts);
    }

    [Fact]
    public void 保存できなかったときは知らせる()
    {
        var stream = new BrokenStream();
        var vm = new AudioRecordingViewModel(_env.CreateContext(), _settings, _doc, _clock, () => _position, () => new AudioClipLibrary(), () => { },
            new AudioTrackRecorder(_ => stream, _ => { }), () => Now, _dir.Path);
        vm.AttachRows(_rows);
        vm.SetArmed(_audio, true);
        Assert.True(vm.Start(0, null));
        stream.Broken = true;
        _position = 10;
        _env.Input.Raise(new float[480]);
        Assert.Null(vm.Finish());
        Assert.Contains("録音を保存できませんでした", _env.Status.Messages[^1]);
        Assert.Empty(_audio.Clips);
    }

    [Fact]
    public void 置かずに捨てるときと_録音中にトラックが消えたときはファイルだけ残す()
    {
        Arm();
        Assert.True(Vm.Start(0, null));
        Feed(4800);
        Assert.Null(Vm.Finish(keep: false));
        Assert.Empty(_audio.Clips);
        Assert.Contains("トラックには置いていません", _env.Status.Messages[^1]);

        Assert.True(Vm.Start(0, null));
        Feed(4800);
        _doc.Project.Tracks.Remove(_audio);
        Assert.Null(Vm.Finish());
        Assert.Empty(_audio.Clips);
        Assert.Equal(2, Directory.GetFiles(_dir.Path).Length);
    }

    [Fact]
    public void 読めない録音でも録った長さでクリップを置く()
    {
        Arm();
        var vm = new AudioRecordingViewModel(_env.CreateContext(), _settings, _doc, _clock, () => _position, () => new AudioClipLibrary(new NullDecoder()), () => { },
            now: () => Now, defaultFolder: _dir.Path);
        vm.AttachRows(_rows);
        vm.SetArmed(_audio, true);
        Assert.True(vm.Start(0, null));
        Feed(4800);
        AudioClipRegion clip = vm.Finish()!;
        Assert.Equal(0.1, clip.DurationSeconds, 3);
    }

    [Fact]
    public void 入力の形式が分からなければ頼んだ形式で録る()
    {
        Arm();
        _env.Input.KeepFormatNull = true;
        Assert.True(Vm.Start(0, null));
        Feed(4800);
        AudioClipRegion clip = Vm.Finish()!;
        Assert.Equal(0.1, clip.DurationSeconds, 3);
    }

    [Fact]
    public void 止める頼みが届く前に止めていたら何もしない()
    {
        var queued = new QueueDispatcher();
        ModeContext c = _env.CreateContext();
        var context = new ModeContext
        {
            Dispatcher = queued,
            Dialogs = c.Dialogs,
            Settings = c.Settings,
            Logger = c.Logger,
            Status = c.Status,
            Navigator = c.Navigator,
            AudioOutput = c.AudioOutput,
            AudioInput = c.AudioInput,
            MidiInput = c.MidiInput,
            SynthesizerFactory = c.SynthesizerFactory,
            PlaylistSink = c.PlaylistSink,
        };
        int requests = 0;
        var vm = new AudioRecordingViewModel(context, _settings, _doc, _clock, () => _position, () => new AudioClipLibrary(), () => requests++,
            now: () => Now, defaultFolder: _dir.Path);
        vm.AttachRows(_rows);
        vm.SetArmed(_audio, true);
        Assert.True(vm.Start(0, null));
        _env.Input.RaiseStopped(null);
        vm.Finish();
        queued.RunAll();
        Assert.Equal(0, requests);
    }

    [Fact]
    public void クリップを置く操作の引数を確かめる()
    {
        var clip = new AudioClipRegion("a.wav", 0, 1);
        Assert.Throws<ArgumentNullException>(() => new MusicSoftware.Sequencer.Editing.AddClipCommand(null!, clip));
        Assert.Throws<ArgumentNullException>(() => new MusicSoftware.Sequencer.Editing.AddClipCommand(_audio, null!));
        var cmd = new MusicSoftware.Sequencer.Editing.AddClipCommand(_audio, clip);
        Assert.Equal("音声クリップの追加", cmd.Name);
        cmd.Execute();
        Assert.Single(_audio.Clips);
        cmd.Undo();
        Assert.Empty(_audio.Clips);
    }

    private sealed class QueueDispatcher : MusicSoftware.Core.Services.IUiDispatcher
    {
        private readonly Queue<Action> _actions = new();

        public void Post(Action action) => _actions.Enqueue(action);

        public bool CheckAccess() => true;

        public void RunAll()
        {
            while (_actions.Count > 0)
            {
                _actions.Dequeue()();
            }
        }
    }

    private sealed class NullDecoder : IAudioClipDecoder
    {
        public string DialogFilter => "";

        public ISampleProvider Open(string path, out IDisposable owner) => throw new InvalidDataException("読めない");
    }

    private sealed class BrokenStream : MemoryStream
    {
        public bool Broken { get; set; }

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (Broken)
            {
                throw new IOException("ディスクがいっぱい");
            }

            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (Broken)
            {
                throw new IOException("ディスクがいっぱい");
            }

            base.Write(buffer);
        }
    }
}
