using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Core.Modes;
using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.IO;
using MusicSoftware.Sampler.Kits;
using MusicSoftware.Sampler.Tests.Fakes;
using MusicSoftware.Sampler.ViewModels;

namespace MusicSoftware.Sampler.Tests;

/// <summary>SamplerMode（入口）と SamplerModeModule（モード本体）のテスト。</summary>
public sealed class SamplerModeTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();

    public void Dispose() => _dir.Dispose();

    private SamplerModeModule Create() => (SamplerModeModule)SamplerMode.Create(_s.CreateContext(), new FakeDecoder(), _dir.Path);

    [Fact]
    public void 入口_IDと名前と並び順_置き場所()
    {
        using SamplerModeModule m = Create();
        Assert.Equal("sampler", m.Id);
        Assert.Equal(SamplerMode.DisplayName, m.DisplayName);
        Assert.Equal(SamplerMode.Description, m.Description);
        Assert.Equal(50, m.Order);
        Assert.True(m.IsAvailable);
        Assert.IsType<SamplerViewModel>(m.ViewModel);
        Assert.Same(m.SamplerViewModel, m.ViewModel);
        Assert.IsAssignableFrom<ISynthesizerFactory>(m);
        Assert.EndsWith(Path.Combine("MusicSoftwareP1", "samples"), SamplerMode.KitDirectory);
        Assert.Throws<ArgumentNullException>(() => SamplerMode.Create(null!));
    }

    [Fact]
    public void 入口_読み込みと保存先を省略してもよい()
    {
        using var m = (IDisposable)SamplerMode.Create(_s.CreateContext());
        Assert.NotNull(m);
    }

    [Fact]
    public void 本体_引数がnullなら例外()
    {
        var kits = new KitRepository(_dir.Path, _s.Logger);
        Assert.Throws<ArgumentNullException>(() => new SamplerModeModule(null!, kits, new WavSampleDecoder()));
        Assert.Throws<ArgumentNullException>(() => new SamplerModeModule(_s.CreateContext(), null!, new WavSampleDecoder()));
        Assert.Throws<ArgumentNullException>(() => new SamplerModeModule(_s.CreateContext(), kits, null!));
    }

    [Fact]
    public void 音源を共通ミキサーへつなぎ_破棄で外す_二重破棄は何もしない()
    {
        SamplerModeModule m = Create();
        Assert.Single(_s.AudioOutput.Sources);
        Assert.Same(m.Engine, _s.AudioOutput.Sources[0]);
        m.Dispose();
        m.Dispose();
        Assert.Equal(1, _s.AudioOutput.Removed);
    }

    [Fact]
    public void 出力につなげなくても使える()
    {
        _s.AudioOutput.Fail = true;
        using SamplerModeModule m = Create();
        Assert.Contains(_s.Logger.Messages, x => x.StartsWith("E:", StringComparison.Ordinal));
        Assert.Contains("サンプラーの音を出力へつなげませんでした", _s.Status.Messages);
    }

    [Fact]
    public void 表示中だけMIDIを受け取る_切替で音と録音を止める()
    {
        using SamplerModeModule m = Create();
        m.OnActivated();
        m.OnActivated();
        Assert.Equal(1, _s.MidiInput.HandlerCount);
        _s.MidiInput.Raise(new MidiMessage(MidiMessageType.NoteOn, 0, 80, 100, 0, 0));
        Assert.Contains(80, m.SamplerViewModel.PressedNotes);

        m.SamplerViewModel.RecordCommand.Execute(null);
        m.OnDeactivated();
        m.OnDeactivated();
        Assert.Equal(0, _s.MidiInput.HandlerCount);
        Assert.Empty(m.SamplerViewModel.PressedNotes);
        Assert.False(m.SamplerViewModel.IsRecording);
    }

    [Fact]
    public async Task キー入力と終了確認と設定の保存()
    {
        using SamplerModeModule m = Create();
        Assert.True(m.HandleKey(new KeyInput("D1", true, false, false, false, false)));
        Assert.False(m.HandleKey(new KeyInput("F5", true, false, false, false, false)));
        Assert.True(await m.CanCloseAsync());
        Assert.Null(((IUnsavedChangesMode)m).UnsavedName);
        Assert.False(await m.SaveChangesAsync()); // キットの名前がない
        m.SaveState();
        Assert.IsType<SamplerSettings>(_s.Settings.Values["sampler"]);
    }

    [Fact]
    public void シーケンサー用の楽器_音色なし_保存したキット()
    {
        using SamplerModeModule m = Create();
        using ISynthesizer empty = m.Create();
        Assert.Equal(string.Empty, empty.PresetName);

        var kits = new KitRepository(_dir.Path, _s.Logger);
        var pads = Enumerable.Repeat(KitPad.Empty, 16).ToArray();
        pads[0] = new KitPad(TestSamples.Constant(10, 0.5f), PadSettings.Default);
        kits.Save("ドラム", new SamplerKit(pads, SamplerPlayStyle.Pads, 0));

        using ISynthesizer synth = m.Create("サンプラー: ドラム (鍵盤)");
        Assert.Equal("サンプラー: ドラム (鍵盤)", synth.PresetName);
        Assert.Contains("サンプラー: ドラム (パッド)", synth.PresetNames);
        synth.NoteOn(72, 1f);
        Assert.Equal(1, ((SamplerEngine)synth).ActiveVoiceCount);
    }

    [Fact]
    public void すべての音を止める_鳴っている音を止め_サンプルの録音は続ける_再生中には出さない()
    {
        using SamplerModeModule m = Create();
        ISoundSourceMode source = m;
        source.SoundingChanged += (_, _) => throw new InvalidOperationException("知らせは来ない");
        source.SoundingChanged -= (_, _) => { };
        m.OnActivated();
        _s.MidiInput.Raise(new MidiMessage(MidiMessageType.NoteOn, 0, 80, 100, 0, 0));
        m.SamplerViewModel.RecordCommand.Execute(null);
        Assert.Contains(80, m.SamplerViewModel.PressedNotes);
        Assert.True(m.SamplerViewModel.IsRecording);
        Assert.False(source.IsSounding);

        source.StopSound();

        Assert.Empty(m.SamplerViewModel.PressedNotes);
        Assert.True(m.SamplerViewModel.IsRecording);   // 録音のデータを失わないよう止めない
    }
}
