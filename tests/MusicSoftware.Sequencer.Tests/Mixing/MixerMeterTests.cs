using MusicSoftware.Audio.Effects;
using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Sequencer.ViewModels.Mixer;

namespace MusicSoftware.Sequencer.Tests.Mixing;

/// <summary>ミキサーの数値表示・ピーク保持・音割れの印・ラウドネス・音量の数値入力（Issue #189）のテスト。docs/tests/シーケンサー_テスト仕様書.md 3.24。</summary>
public class MixerMeterTests
{
    private static readonly EffectTypeInfo[] Types = { new("fake", "偽") };
    private readonly FakeEffectFactory _factory = new();
    private readonly SequencerDocument _doc = new();

    private MixerViewModel Create(int tracks = 1, int buses = 0)
    {
        for (int i = 1; i < tracks; i++)
        {
            _doc.Project.Tracks.Add(new SequencerTrack { Name = $"トラック {i + 1}" });
        }

        for (int b = 0; b < buses; b++)
        {
            MixerEditing.AddBus(_doc.Project);
        }

        var vm = new MixerViewModel(_doc, _factory.Create, Types);
        _doc.Changed += (_, _) => vm.Refresh();
        return vm;
    }

    // ── ピーク保持・数値・印 ──

    [Fact]
    public void はじめはピークなし_LUFSは未計測()
    {
        MixerViewModel vm = Create();
        Assert.Equal(0, vm.Strips[0].PeakLevel);
        Assert.Equal("-∞", vm.Strips[0].PeakText);
        Assert.False(vm.Strips[0].IsClipped);
        Assert.Equal("-- LUFS", vm.Master.LufsText);
    }

    [Fact]
    public void ピークを保持して数値を出し_保持の間は下がらない()
    {
        MixerViewModel vm = Create();
        var changed = new List<string?>();
        vm.Strips[0].PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.UpdateMeters(new MixerMeters(new[] { 0.5f }, Array.Empty<float>(), 0.5f, 0.1));
        Assert.Equal("-6.0", vm.Strips[0].PeakText);
        Assert.Contains(nameof(MixerStripViewModel.PeakText), changed);
        changed.Clear();
        vm.UpdateMeters(new MixerMeters(new[] { 0.1f }, Array.Empty<float>(), 0.1f, 1.0));
        Assert.Equal("-6.0", vm.Strips[0].PeakText);
        Assert.DoesNotContain(nameof(MixerStripViewModel.PeakText), changed);   // 変わらなければ知らせない
        Assert.True(vm.Strips[0].PeakLevel > vm.Strips[0].Meter);
    }

    [Fact]
    public void ゼロdBを超えたら印が点き_イベントで知らせ_数値に正の符号()
    {
        MixerViewModel vm = Create(2, 1);
        int clipped = 0;
        vm.Clipped += (_, _) => clipped++;
        vm.UpdateMeters(new MixerMeters(new[] { 1.2f, 0.1f }, new[] { 0.1f }, 0.5f, 0.1));
        Assert.True(vm.Strips[0].IsClipped);
        Assert.False(vm.Strips[1].IsClipped);
        Assert.False(vm.Strips[2].IsClipped);   // バス
        Assert.False(vm.Master.IsClipped);
        Assert.StartsWith("+1.", vm.Strips[0].PeakText);
        Assert.Equal(1, clipped);

        vm.UpdateMeters(new MixerMeters(new[] { 1.2f, 0.1f }, new[] { 0.1f }, 0.5f, 0.1));
        Assert.Equal(1, clipped);   // 点いたままなら知らせない
    }

    [Fact]
    public void バスとマスターの割れも印になる()
    {
        MixerViewModel vm = Create(1, 1);
        int clipped = 0;
        vm.Clipped += (_, _) => clipped++;
        vm.UpdateMeters(new MixerMeters(new[] { 0.1f }, new[] { 1f }, 0.1f, 0.1));
        Assert.True(vm.Strips[1].IsClipped);
        vm.UpdateMeters(new MixerMeters(new[] { 0.1f }, new[] { 0.1f }, 1f, 0.1));
        Assert.True(vm.Master.IsClipped);
        Assert.Equal(2, clipped);
    }

    [Fact]
    public void 印はfalseを入れると消え_trueは入れても変わらない()
    {
        MixerViewModel vm = Create();
        MixerStripViewModel strip = vm.Strips[0];
        strip.IsClipped = true;
        Assert.False(strip.IsClipped);
        vm.UpdateMeters(new MixerMeters(new[] { 1f }, Array.Empty<float>(), 0f, 0.1));
        var changed = new List<string?>();
        strip.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        strip.IsClipped = false;
        Assert.False(strip.IsClipped);
        Assert.Equal(new[] { nameof(MixerStripViewModel.IsClipped) }, changed);
        strip.IsClipped = false;   // 消えているときは知らせない
        Assert.Single(changed);
    }

    [Fact]
    public void 数値を押すとピークと印が消える_すべて消すも使える()
    {
        MixerViewModel vm = Create();
        vm.UpdateMeters(new MixerMeters(new[] { 1f }, Array.Empty<float>(), 1f, 0.1));
        vm.Strips[0].ClearPeakCommand.Execute(null);
        Assert.False(vm.Strips[0].IsClipped);
        Assert.Equal("-∞", vm.Strips[0].PeakText);
        Assert.Equal(0, vm.Strips[0].PeakLevel);
        Assert.True(vm.Master.IsClipped);
        vm.ClearAllPeaks();
        Assert.False(vm.Master.IsClipped);
    }

    [Theory]
    [InlineData(-60f, "-∞")]
    [InlineData(-80f, "-∞")]
    [InlineData(-59.95f, "-60.0")]
    [InlineData(0f, "0.0")]
    [InlineData(1.24f, "+1.2")]
    public void ピークの数値の形(float db, string expected) => Assert.Equal(expected, MixerStripViewModel.FormatPeak(db));

    [Fact]
    public void マスターにラウドネスを出す()
    {
        MixerViewModel vm = Create();
        vm.UpdateMeters(new MixerMeters(new[] { 0.1f }, Array.Empty<float>(), 0.1f, 0.1, -14.24));
        Assert.Equal("-14.2 LUFS", vm.Master.LufsText);
    }

    // ── 音量の数値入力 ──

    [Fact]
    public void ダブルクリックで今の値を入れて入力を始め_Enterで決める()
    {
        MixerViewModel vm = Create();
        MixerStripViewModel strip = vm.Strips[0];
        strip.Volume = 0.5f;
        strip.BeginEditVolumeCommand.Execute(null);
        Assert.True(strip.IsEditingVolume);
        Assert.Equal("-6.0", strip.VolumeInput);
        strip.VolumeInput = "-12";
        strip.CommitVolumeCommand.Execute(null);
        Assert.False(strip.IsEditingVolume);
        Assert.Equal("-12.0 dB", strip.VolumeText);
        Assert.True(_doc.History.CanUndo);   // 元に戻せる
    }

    [Fact]
    public void 無音のときは負の無限大を入れておき_無音を入れられる()
    {
        MixerViewModel vm = Create();
        MixerStripViewModel strip = vm.Master;
        strip.Volume = 0;
        strip.BeginEditVolumeCommand.Execute(null);
        Assert.Equal("-∞", strip.VolumeInput);
        strip.Volume = 1;
        strip.VolumeInput = "-inf";
        Assert.True(strip.CommitVolumeInput());
        Assert.Equal(0, strip.Volume);
    }

    [Fact]
    public void 読めない数値は音量を変えずに入力を続ける()
    {
        MixerViewModel vm = Create(1, 1);
        MixerStripViewModel bus = vm.Strips[1];
        double before = bus.Volume;
        bus.BeginEditVolumeCommand.Execute(null);
        bus.VolumeInput = "大きく";
        Assert.False(bus.CommitVolumeInput());
        Assert.True(bus.IsEditingVolume);
        Assert.Equal(before, bus.Volume);
    }

    [Fact]
    public void 入力していないときの決定は何もしない_Escで取り消す()
    {
        MixerViewModel vm = Create();
        MixerStripViewModel strip = vm.Strips[0];
        strip.VolumeInput = "-3";
        Assert.False(strip.CommitVolumeInput());
        strip.BeginEditVolumeCommand.Execute(null);
        strip.VolumeInput = "-3";
        strip.CancelEditVolumeCommand.Execute(null);
        Assert.False(strip.IsEditingVolume);
        Assert.NotEqual("-3.0 dB", strip.VolumeText);
        strip.VolumeInput = null!;
        Assert.Equal("", strip.VolumeInput);
    }
}
