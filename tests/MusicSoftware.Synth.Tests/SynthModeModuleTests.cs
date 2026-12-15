using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Core.Modes;
using MusicSoftware.Synth.Engine;
using MusicSoftware.Synth.Presets;
using MusicSoftware.Synth.Tests.Fakes;
using MusicSoftware.Synth.ViewModels;

namespace MusicSoftware.Synth.Tests;

/// <summary>SynthModeModule（モード本体）のテスト。</summary>
public sealed class SynthModeModuleTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();

    public void Dispose() => _dir.Dispose();

    private SynthModeModule Create() => new(_s.CreateContext(), new PresetRepository(_dir.Path));

    [Fact]
    public void 作成_引数のnullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new SynthModeModule(null!, new PresetRepository(_dir.Path)));
        Assert.Throws<ArgumentNullException>(() => new SynthModeModule(_s.CreateContext(), null!));
    }

    [Fact]
    public void 作成_モードの情報と音の出力()
    {
        using SynthModeModule m = Create();
        Assert.Equal(ModeIds.Synth, m.Id);
        Assert.Equal(SynthMode.DisplayName, m.DisplayName);
        Assert.Equal(SynthMode.Description, m.Description);
        Assert.Equal(SynthMode.Order, m.Order);
        Assert.True(m.IsAvailable);
        Assert.Same(m.SynthViewModel, m.ViewModel);
        Assert.Same(m.Engine, Assert.Single(_s.AudioOutput.Sources));
    }

    [Fact]
    public void 作成_出力につなげなくても動く()
    {
        _s.AudioOutput.Fail = true;
        using SynthModeModule m = Create();
        Assert.Contains(_s.Logger.Messages, x => x.StartsWith("E:"));
        Assert.Single(_s.Status.Messages);
    }

    [Fact]
    public void 作成_前回の設定を読む()
    {
        _s.Settings.Values[ModeIds.Synth] = new SynthSettings { Octave = 2 };
        using SynthModeModule m = Create();
        Assert.Equal(2, m.SynthViewModel.Octave);
    }

    // 条件 !IsMidiConnected && !_midiHintShown（MCC はテスト仕様書の表 M-7）
    [Fact]
    public void 表示_MIDIを購読し_未接続なら1回だけ知らせる()
    {
        using SynthModeModule m = Create();
        m.OnActivated();
        m.OnActivated();                          // 2回呼んでも購読は1つ
        Assert.Equal(1, _s.MidiInput.HandlerCount);
        Assert.Single(_s.Status.Messages);
        m.OnDeactivated();
        Assert.Equal(0, _s.MidiInput.HandlerCount);
        m.OnDeactivated();                        // 購読していなくても安全
        m.OnActivated();
        Assert.Single(_s.Status.Messages);
    }

    [Fact]
    public void 表示_MIDI接続中なら知らせない_メッセージを受け取る()
    {
        _s.MidiInput.CurrentDevice = "鍵盤";
        using SynthModeModule m = Create();
        m.OnActivated();
        Assert.Empty(_s.Status.Messages);
        _s.MidiInput.Raise(new MidiMessage(MidiMessageType.NoteOn, 0, 60, 100, 0, 0));
        Assert.Equal(new[] { 60 }, m.SynthViewModel.PressedNotes);
    }

    [Fact]
    public void 表示中_MIDIキーボードの抜き差しで接続の表示を更新する_外すと購読をやめる()
    {
        using SynthModeModule m = Create();
        m.OnActivated();
        Assert.Equal(1, _s.MidiInput.DevicesChangedHandlerCount);
        Assert.Equal("MIDI: 未接続", m.SynthViewModel.MidiStatus);

        _s.MidiInput.CurrentDevice = "鍵盤";
        _s.MidiInput.RaiseDevicesChanged();
        Assert.Equal("MIDI: 接続中（鍵盤）", m.SynthViewModel.MidiStatus);
        Assert.True(m.SynthViewModel.IsMidiConnected);

        m.OnDeactivated();
        Assert.Equal(0, _s.MidiInput.DevicesChangedHandlerCount);
    }

    [Fact]
    public void キー入力_タブ切替でPCキーを離す()
    {
        using SynthModeModule m = Create();
        m.OnActivated();
        Assert.True(m.HandleKey(new KeyInput("A", true, false, false, false, false)));
        Assert.NotEmpty(m.SynthViewModel.PressedNotes);
        m.OnDeactivated();
        Assert.Empty(m.SynthViewModel.PressedNotes);
    }

    [Fact]
    public async Task 終了_いつでも終了できる_設定を保存する()
    {
        using SynthModeModule m = Create();
        Assert.True(await m.CanCloseAsync());
        m.SynthViewModel.Octave = 6;
        m.SaveState();
        Assert.Equal(6, Assert.IsType<SynthSettings>(_s.Settings.Values[ModeIds.Synth]).Octave);
    }

    [Fact]
    public void 楽器の作成_シーケンサー用()
    {
        using SynthModeModule m = Create();
        ISynthesizer a = m.Create("パッド");
        Assert.Equal("パッド", a.PresetName);
        ISynthesizer b = m.Create();
        Assert.Equal(BuiltInPresets.DefaultName, b.PresetName);
        Assert.NotSame(a, b);
        Assert.IsType<SynthEngine>(a);
        Assert.DoesNotContain(_s.AudioOutput.Sources, x => x == a);
    }

    [Fact]
    public void 破棄_出力から外し_MIDIの購読をやめる_2回目は何もしない()
    {
        SynthModeModule m = Create();
        m.OnActivated();
        m.Dispose();
        Assert.Empty(_s.AudioOutput.Sources);
        Assert.Equal(0, _s.MidiInput.HandlerCount);
        m.Dispose();
        Assert.Equal(1, _s.AudioOutput.Removed);
    }

    [Fact]
    public void 破棄_出力につながっていなくても安全()
    {
        _s.AudioOutput.Fail = true;
        SynthModeModule m = Create();
        m.Dispose();
    }

    [Fact]
    public void すべての音を止める_PCキーを離しMIDIの音も消す_再生中には出さない()
    {
        using SynthModeModule m = Create();
        ISoundSourceMode source = m;
        source.SoundingChanged += (_, _) => throw new InvalidOperationException("知らせは来ない");
        source.SoundingChanged -= (_, _) => { };
        m.OnActivated();
        Assert.True(m.HandleKey(new KeyInput("A", true, false, false, false, false)));
        _s.MidiInput.Raise(new MidiMessage(MidiMessageType.NoteOn, 0, 72, 100, 0, 0));
        m.Engine.Read(new float[256]);
        Assert.True(m.Engine.ActiveVoiceCount >= 2);
        Assert.False(source.IsSounding);   // 鍵盤を押している間だけ鳴る音は「再生中」に出さない

        source.StopSound();
        m.Engine.Read(new float[256]);

        Assert.All(m.SynthViewModel.PressedNotes, n => Assert.Equal(72, n));   // PC キーの音は離した
        Assert.Equal(0, m.Engine.ActiveVoiceCount);
    }
}
