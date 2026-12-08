using MusicSoftware.Core.Assets;
using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.Kits;
using MusicSoftware.Sampler.Tests.Fakes;
using MusicSoftware.Sampler.ViewModels;
using NAudio.Wave;

namespace MusicSoftware.Sampler.Tests.ViewModels;

/// <summary>素材ブラウザとの連携（OpenKit / LoadFileToSelectedPad / IAssetProvider / IAssetLoadTarget）のテスト。</summary>
public sealed class SamplerAssetTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();
    private readonly FakeDecoder _decoder = new();
    private readonly SamplerEngine _engine = new();
    private readonly KitRepository _kits;

    public SamplerAssetTests()
    {
        _kits = new KitRepository(_dir.Path, _s.Logger);
        _decoder.Buffers["a.wav"] = TestSamples.Constant(4800, 0.5f);
        _decoder.Buffers["/x/b.wav"] = TestSamples.Constant(4800, 0.5f);
        _decoder.Errors["bad.wav"] = new InvalidDataException("壊れ");
    }

    public void Dispose()
    {
        _engine.Dispose();
        _dir.Dispose();
    }

    private SamplerViewModel Create() =>
        new(_engine, _kits, _decoder, _s.Dialogs, _s.Status, _s.Dispatcher, _s.AudioInput, new SamplerSettings());

    private void SaveKit(string name)
    {
        SamplerViewModel vm = Create();
        vm.LoadFileToSelectedPad("a.wav");
        vm.KitName = name;
        vm.SaveKitCommand.Execute(null);
    }

    private void StartRecording(SamplerViewModel vm)
    {
        _s.AudioInput.ActualFormat = WaveFormat.CreateIeeeFloatWaveFormat(48000, 1);
        vm.RecordCommand.Execute(null);
        Assert.True(vm.IsRecording);
    }

    // 条件：録音中か／パッドに音があるか（あれば置き換えの確認）／読めるか（判定条件・条件網羅）
    [Fact]
    public void パッドへ読み込み_空のパッドは確認せずに入る()
    {
        SamplerViewModel vm = Create();
        vm.SelectedPadIndex = 2;
        Assert.True(vm.LoadFileToSelectedPad("/x/b.wav"));
        Assert.True(vm.Pads[2].HasSample);
        Assert.Equal("b", vm.Pads[2].Name);
        Assert.True(vm.IsDirty);
        Assert.Contains("パッド 3 に「b.wav」を読み込みました", _s.Status.Messages);
        Assert.Empty(_s.Dialogs.Confirms);
    }

    [Fact]
    public void パッドへ読み込み_音があれば置き換えを確認する()
    {
        SamplerViewModel vm = Create();
        vm.LoadFileToSelectedPad("a.wav");

        _s.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(vm.LoadFileToSelectedPad("/x/b.wav"));
        Assert.Equal("a", vm.Pads[0].Name);

        _s.Dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(vm.LoadFileToSelectedPad("/x/b.wav"));
        Assert.Equal("b", vm.Pads[0].Name);
        Assert.Equal(2, _s.Dialogs.Confirms.Count);
    }

    [Fact]
    public void パッドへ読み込み_読めない_録音中_null()
    {
        SamplerViewModel vm = Create();
        Assert.False(vm.LoadFileToSelectedPad("bad.wav"));
        Assert.Contains(_s.Dialogs.Errors, e => e.Contains("壊れ", StringComparison.Ordinal));

        StartRecording(vm);
        Assert.False(vm.LoadFileToSelectedPad("a.wav"));
        Assert.Contains("録音中はパッドへ読み込めません", _s.Status.Messages);
        Assert.Throws<ArgumentNullException>(() => vm.LoadFileToSelectedPad(null!));
    }

    // 条件：録音中か／変更を破棄してよいか／読めるか
    [Fact]
    public void キットを開く_名前で開ける_読めなければエラー()
    {
        SaveKit("ドラム");
        SamplerViewModel vm = Create();

        Assert.True(vm.OpenKit("ドラム"));
        Assert.Equal("ドラム", vm.CurrentKitName);
        Assert.False(vm.OpenKit("ないキット"));
        Assert.Contains(_s.Dialogs.Errors, e => e.Contains("ないキット", StringComparison.Ordinal));
        Assert.Throws<ArgumentNullException>(() => vm.OpenKit(null!));
    }

    [Fact]
    public void キットを開く_未保存の変更を破棄しなければ開かない_録音中も開かない()
    {
        SaveKit("ドラム");
        SamplerViewModel vm = Create();
        vm.LoadFileToSelectedPad("a.wav");

        _s.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(vm.OpenKit("ドラム"));
        Assert.Null(vm.CurrentKitName);

        StartRecording(vm);
        Assert.False(vm.OpenKit("ドラム"));
        Assert.Contains("録音中はキットを開けません", _s.Status.Messages);
    }

    [Fact]
    public void 一覧のキットを開くコマンドも同じ処理()
    {
        SaveKit("ドラム");
        SamplerViewModel vm = Create();
        vm.SelectedKitName = "ドラム";
        vm.LoadKitCommand.Execute(null);
        Assert.Equal("ドラム", vm.CurrentKitName);
    }
}

/// <summary>モード本体の素材ブラウザ連携。</summary>
public sealed class SamplerModuleAssetTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();

    public void Dispose() => _dir.Dispose();

    private SamplerModeModule Create(FakeDecoder? decoder = null) =>
        (SamplerModeModule)SamplerMode.Create(_s.CreateContext(), decoder ?? new FakeDecoder(), _dir.Path);

    [Fact]
    public void 素材_キットの一覧と試聴用の音色名()
    {
        new KitRepository(_dir.Path, _s.Logger).Save("ドラム", SamplerKit.Empty);
        using SamplerModeModule m = Create();

        AssetReference kit = Assert.Single(m.ListAssets());
        Assert.Equal(new AssetReference(AssetKind.SamplerKit, "ドラム", null, "サンプラー: ドラム (パッド)"), kit);
        Assert.Equal("サンプラー", m.AssetSourceName);
        Assert.Equal(SamplerMode.Id, ((IAssetLoadTarget)m).ModeId);
    }

    [Theory]
    [InlineData(AssetKind.SamplerKit, "サンプラーで開く")]
    [InlineData(AssetKind.Loop, "サンプラーのパッドへ")]
    [InlineData(AssetKind.OneShot, "サンプラーのパッドへ")]
    [InlineData(AssetKind.LongAudio, "サンプラーのパッドへ")]
    [InlineData(AssetKind.SynthPreset, null)]
    [InlineData(AssetKind.EffectPreset, null)]
    public void 読み込み_ボタンの名前(AssetKind kind, string? expected)
    {
        using SamplerModeModule m = Create();
        Assert.Equal(expected, m.GetLoadLabel(kind));
    }

    // 条件 IsAudio(Kind) && FilePath != null && 読み込み成功（複数条件網羅）
    [Fact]
    public void 読み込み_種類ごとに振り分ける()
    {
        new KitRepository(_dir.Path, _s.Logger).Save("ドラム", SamplerKit.Empty);
        var decoder = new FakeDecoder();
        decoder.Buffers["/a.wav"] = TestSamples.Constant(4800, 0.5f);
        decoder.Errors["/bad.wav"] = new InvalidDataException("x");
        using SamplerModeModule m = Create(decoder);

        Assert.True(m.LoadAsset(new AssetReference(AssetKind.SamplerKit, "ドラム", null)));
        Assert.True(m.LoadAsset(new AssetReference(AssetKind.OneShot, "a", "/a.wav")));
        Assert.False(m.LoadAsset(new AssetReference(AssetKind.OneShot, "bad", "/bad.wav")));
        Assert.False(m.LoadAsset(new AssetReference(AssetKind.Loop, "a", null)));
        Assert.False(m.LoadAsset(new AssetReference(AssetKind.SynthPreset, "a", "/a.wav")));
        Assert.Throws<ArgumentNullException>(() => m.LoadAsset(null!));
    }
}
