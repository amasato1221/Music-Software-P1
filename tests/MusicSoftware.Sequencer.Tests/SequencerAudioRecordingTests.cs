using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// シーケンサーの画面から音声トラックへ録音する流れ（Issue #115）のテスト。
/// 48000Hz・テンポ 120 なので 1 ティック＝50 フレーム、1 小節＝1920 ティック。
/// </summary>
public sealed class SequencerAudioRecordingTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly TempDir _dir = new();
    private readonly SequencerViewModel _vm;
    private readonly SequencerTrack _audio;

    public SequencerAudioRecordingTests()
    {
        _vm = new SequencerViewModel(_env.CreateContext());

        // 録音は曲の素材フォルダに入れる（テストの一時フォルダの中）
        _env.Dialogs.SaveResults.Enqueue(_dir.File("曲.msproj"));
        Assert.True(_vm.Save());
        _audio = new SequencerTrack { Name = "歌", Kind = TrackKind.Audio };
        _vm.Document.History.Execute(new AddTrackCommand(_vm.Document.Project, _audio, 1));
    }

    public void Dispose()
    {
        _vm.Dispose();
        _dir.Dispose();
    }

    private TrackViewModel AudioRow => _vm.Tracks.Single(t => ReferenceEquals(t.Model, _audio));

    /// <summary>再生を進め、その分の入力を渡す（frames フレーム）。</summary>
    private void Advance(int frames)
    {
        _vm.Player.Read(new float[frames * 2]);
        _env.Input.Raise(Enumerable.Repeat(0.3f, frames).ToArray());
    }

    [Fact]
    public void 録音待ちがなければ今までどおりMIDIの録音()
    {
        _vm.ToggleRecord();
        Assert.True(_vm.IsRecording);
        Assert.False(_vm.AudioRecording.IsRecording);
        Assert.Empty(_env.Input.Starts);
        _vm.ToggleRecord();
        Assert.False(_vm.IsRecording);
    }

    [Fact]
    public void 録音待ちの音声トラックへカウントインの後から録り_止めると再生位置にクリップを置く()
    {
        AudioRow.IsArmed = true;
        _vm.Seek(1920);
        _vm.ToggleRecord();
        Assert.True(_vm.IsRecording);
        Assert.True(_vm.IsPlaying);
        Assert.True(_vm.AudioRecording.IsRecording);
        Assert.Equal(0, _vm.Player.PositionTick);   // 1小節のカウントイン
        Advance(1920 * 50);   // カウントイン（捨てる）
        Advance(4800);
        _vm.RefreshPosition();
        Assert.Equal(0.3, _vm.AudioRecording.InputLevel, 3);
        _vm.ToggleRecord();
        Assert.False(_vm.IsRecording);
        Assert.False(_vm.IsPlaying);
        Assert.True(_vm.Player.StopAtEnd);
        AudioClipRegion clip = Assert.Single(_audio.Clips);
        Assert.Equal(1920, clip.StartTick);
        Assert.Equal(0.1, clip.DurationSeconds, 3);
        Assert.StartsWith(Path.Combine(_dir.Path, "曲_素材", "録音"), clip.FilePath);
        Assert.Equal("音声の録音", _vm.Document.History.UndoName);
        Assert.NotNull(_vm.Player.Snapshot.Tracks[1].Clips.SingleOrDefault());   // 再生データにも入る
    }

    [Fact]
    public void ループがオンならループ範囲の始めから録り_終わりで自動で止まる_再生中から始めても頭から()
    {
        _vm.CountInEnabled = false;
        _vm.SetLoopRange(480, 960);   // 480 ティック＝24000 フレーム
        _vm.LoopEnabled = true;
        AudioRow.IsArmed = true;
        _vm.TogglePlay();
        _vm.ToggleRecord();
        Assert.Equal(480, _vm.Player.PositionTick);
        Advance(12000);
        Assert.True(_vm.IsRecording);
        Advance(16800);   // ループの終わりを越えた（遅れの補正 0 なので 24000 フレームで止まる）
        Assert.False(_vm.IsRecording);
        Assert.False(_vm.IsPlaying);
        AudioClipRegion clip = Assert.Single(_audio.Clips);
        Assert.Equal(480, clip.StartTick);
        Assert.Equal(0.5, clip.DurationSeconds, 3);
    }

    [Fact]
    public void デバイスを開けなければ録音にならない()
    {
        AudioRow.IsArmed = true;
        _env.Input.StartError = new InvalidOperationException("使用中");
        _vm.ToggleRecord();
        Assert.False(_vm.IsRecording);
        Assert.False(_vm.IsPlaying);
    }

    [Fact]
    public void 録音中に曲を開き直したら置かずに止める()
    {
        AudioRow.IsArmed = true;
        _vm.CountInEnabled = false;
        _vm.ToggleRecord();
        Advance(4800);
        _vm.Document.Load(new SequencerProject(), null);
        Assert.False(_vm.IsRecording);
        Assert.False(_vm.AudioRecording.IsRecording);
        Assert.Null(_vm.AudioRecording.ArmedTrack);   // トラックがなくなったので外れる
        Assert.Empty(_audio.Clips);
    }

    [Fact]
    public void 録音中に閉じたら止める()
    {
        AudioRow.IsArmed = true;
        _vm.ToggleRecord();
        _vm.Dispose();
        Assert.False(_vm.AudioRecording.IsRecording);
        Assert.False(_env.Input.IsRunning);
    }

    [Fact]
    public void モードを初めて表示したときに入力デバイスの一覧を取る()
    {
        _env.Input.Devices.Add(new AudioDeviceInfo("a", "マイク", true));
        using var module = new SequencerModule(_env.CreateContext());
        module.OnActivated();
        Assert.Equal(2, module.Sequencer.AudioRecording.Devices.Count);
        module.OnDeactivated();
        _env.Input.Devices.Add(new AudioDeviceInfo("b", "ライン", false));
        module.OnActivated();
        Assert.Equal(2, module.Sequencer.AudioRecording.Devices.Count);   // 2回目は取り直さない
    }
}
