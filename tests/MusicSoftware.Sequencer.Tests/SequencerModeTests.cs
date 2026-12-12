using MusicSoftware.Audio.Midi;
using MusicSoftware.Core.Modes;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>SequencerMode（モードの入口）と SequencerModule のテスト。</summary>
public class SequencerModeTests
{
    [Fact]
    public void 作成_IDと並び順と名前()
    {
        var env = new TestEnvironment();
        using IModeModule module = SequencerMode.Create(env.CreateContext());
        Assert.Equal(ModeIds.Sequencer, module.Id);
        Assert.Equal(SequencerMode.Order, module.Order);
        Assert.Equal(SequencerMode.DisplayName, module.DisplayName);
        Assert.Equal(SequencerMode.Description, module.Description);
    }

    [Fact]
    public void 作成_本物のシーケンサー()
    {
        var env = new TestEnvironment();
        using IModeModule module = SequencerMode.Create(env.CreateContext());
        Assert.True(module.IsAvailable);
        Assert.IsType<SequencerViewModel>(module.ViewModel);
        Assert.Single(env.Output.Sources);
    }

    [Fact]
    public void 作成_共通サービスがnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => SequencerMode.Create(null!));
        Assert.Throws<ArgumentNullException>(() => new SequencerModule(null!));
    }

    [Fact]
    public void 表示中だけMIDIを受け取る_最初の表示で楽器を作り直す()
    {
        var env = new TestEnvironment();
        using var module = new SequencerModule(env.CreateContext());
        int before = env.Factory.Created.Count;
        module.OnActivated();
        module.OnActivated();
        Assert.True(module.IsActive);
        Assert.Equal(1, env.Midi.SubscriberCount);
        Assert.Equal(before + 1, env.Factory.Created.Count);
        Assert.True(env.Factory.Created[0].Disposed);

        env.Midi.Raise(new MidiMessage(MidiMessageType.NoteOn, 0, 60, 100, 0, 0));
        Assert.Contains(60, env.Factory.Created[^1].On);

        module.OnDeactivated();
        module.OnDeactivated();
        Assert.False(module.IsActive);
        Assert.Equal(0, env.Midi.SubscriberCount);

        // 2回目の表示では作り直さない
        module.OnActivated();
        Assert.Equal(before + 1, env.Factory.Created.Count);
    }

    [Fact]
    public void 再生中に最初の表示をしたら楽器は作り直さない()
    {
        var env = new TestEnvironment();
        using var module = new SequencerModule(env.CreateContext());
        module.Sequencer.Document.SelectedTrack!.Notes.Add(new NoteEvent(0, 4800, 60, 100));
        module.Sequencer.Document.MarkSettingsChanged();
        module.Sequencer.TogglePlay();
        int before = env.Factory.Created.Count;
        module.OnActivated();
        Assert.Equal(before, env.Factory.Created.Count);
    }

    [Fact]
    public async Task キー入力_終了確認_設定の保存_破棄()
    {
        var env = new TestEnvironment();
        var module = new SequencerModule(env.CreateContext());
        Assert.True(module.HandleKey(new KeyInput("Space", true, false, false, false, false)));
        Assert.True(await module.CanCloseAsync());
        Assert.Null(((IUnsavedChangesMode)module).UnsavedName);
        module.Sequencer.Document.MarkSettingsChanged();
        env.Dialogs.ConfirmResults.Enqueue(false);
        Assert.False(await module.CanCloseAsync());
        Assert.Equal("無題", module.UnsavedName);
        Assert.False(await module.SaveChangesAsync()); // 保存先を選ばなかった
        module.SaveState();
        Assert.IsType<SequencerSettings>(env.Settings.Values[ModeIds.Sequencer]);
        module.OnActivated();
        module.Dispose();
        Assert.Empty(env.Output.Sources);
        Assert.Equal(0, env.Midi.SubscriberCount);
        module.Dispose();
    }

    [Fact]
    public void 音を出すモード_再生中を知らせ_止めると停止する_表示から外れても再生は続ける()
    {
        var env = new TestEnvironment();
        using var module = new SequencerModule(env.CreateContext());
        ISoundSourceMode source = module;
        int changed = 0;
        source.SoundingChanged += (_, _) => changed++;
        module.Sequencer.Document.History.Execute(new AddNotesCommand(
            module.Sequencer.Document.SelectedTrack!, new[] { new NoteEvent(0, 4800, 60, 100) }));

        Assert.False(source.IsSounding);
        source.StopSound();   // 鳴っていなければ何もしない
        Assert.Equal(0, changed);

        module.Sequencer.TogglePlay();
        Assert.True(source.IsSounding);
        Assert.Equal(1, changed);

        module.OnActivated();
        module.OnDeactivated();   // 曲を流すモードなので続ける（詳細設計書 2.21）
        Assert.True(module.Sequencer.Player.IsPlaying);

        source.StopSound();
        Assert.False(source.IsSounding);
        Assert.False(module.Sequencer.Player.IsPlaying);
        Assert.Equal(2, changed);
    }
}
