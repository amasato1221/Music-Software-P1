using MusicSoftware.Core.Modes;
using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.Kits;
using MusicSoftware.Sampler.Tests.Fakes;
using MusicSoftware.Sampler.ViewModels;

namespace MusicSoftware.Sampler.Tests.ViewModels;

/// <summary>サンプラーの元に戻す・やり直しのテスト（U-SP-xx）。</summary>
public sealed class SamplerUndoTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();
    private readonly FakeDecoder _decoder = new();
    private readonly SamplerEngine _engine = new();
    private readonly KitRepository _kits;

    public SamplerUndoTests()
    {
        _kits = new KitRepository(_dir.Path, _s.Logger);
        _decoder.Buffers["a.wav"] = TestSamples.Constant(4800, 0.5f);
        _decoder.Buffers["b.wav"] = TestSamples.Constant(9600, 0.5f);
    }

    public void Dispose()
    {
        _engine.Dispose();
        _dir.Dispose();
    }

    private SamplerViewModel Create() =>
        new(_engine, _kits, _decoder, _s.Dialogs, _s.Status, _s.Dispatcher, _s.AudioInput, new SamplerSettings());

    private static void Load(SamplerViewModel vm, FakeServices s, params string[] files)
    {
        s.Dialogs.OpenResult.Clear();
        s.Dialogs.OpenResult.AddRange(files);
        vm.LoadFileCommand.Execute(null);
        s.Dialogs.OpenResult.Clear();
    }

    [Fact]
    public void U_SP_01_モジュールは履歴を公開する()
    {
        using var module = (SamplerModeModule)SamplerMode.Create(_s.CreateContext(), new FakeDecoder(), _dir.Path);
        IUndoableMode undoable = module;
        Assert.Same(module.SamplerViewModel.History, undoable.History);
    }

    [Fact]
    public void U_SP_02_複数ファイルの読み込みは1回で戻せる()
    {
        SamplerViewModel vm = Create();
        Load(vm, _s, "a.wav", "b.wav");
        Assert.True(vm.Pads[0].HasSample);
        Assert.True(vm.Pads[1].HasSample);
        Assert.Equal(new[] { "音の読み込み" }, vm.History.UndoNames);

        vm.History.Undo();
        Assert.False(vm.Pads[0].HasSample);
        Assert.False(vm.Pads[1].HasSample);
        vm.History.Redo();
        Assert.True(vm.Pads[1].HasSample);
    }

    [Fact]
    public void U_SP_03_読み込むファイルがなければ積まない()
    {
        SamplerViewModel vm = Create();
        Load(vm, _s);
        Assert.False(vm.History.CanUndo);
    }

    [Fact]
    public void U_SP_04_クリアを戻すと音と波形が戻る()
    {
        SamplerViewModel vm = Create();
        Load(vm, _s, "a.wav");
        vm.ClearPadCommand.Execute(null);
        Assert.Equal("パッド 1：クリア", vm.History.UndoName);
        Assert.False(vm.SelectedHasSample);
        vm.History.Undo();
        Assert.True(vm.SelectedHasSample);
        Assert.NotEmpty(vm.Peaks);
    }

    [Fact]
    public void U_SP_05_スライダーの連続した変更はまとまり_別の値は別の操作()
    {
        SamplerViewModel vm = Create();
        Load(vm, _s, "a.wav");
        vm.History.Clear();
        double volume = vm.Volume;
        vm.Volume = 0.5;
        vm.Volume = 0.4;
        vm.RegionStart = 0.1;
        vm.RegionStart = 0.2;
        Assert.Equal(new[] { "パッド 1：鳴らし始める位置の変更", "パッド 1：音量の変更" }, vm.History.UndoNames);
        vm.History.Undo();
        Assert.Equal(0, vm.RegionStart, 4);
        vm.History.Undo();
        Assert.Equal(volume, vm.Volume, 4);
    }

    [Fact]
    public void U_SP_06_各設定の名前_オンオフはまとめない()
    {
        SamplerViewModel vm = Create();
        Load(vm, _s, "a.wav");
        vm.History.Clear();
        vm.RegionEnd = 0.9;
        vm.LoopStart = 0.2;
        vm.LoopEnd = 0.8;
        vm.LoopEnabled = true;
        vm.LoopEnabled = false;
        vm.RootNote = 50;
        vm.IsGate = !vm.IsGate;
        vm.IsGate = !vm.IsGate;
        vm.AttackMs = 30;
        vm.ReleaseMs = 300;
        vm.ResetRegionCommand.Execute(null);
        vm.Volume = vm.Volume; // 同じ値は積まない
        Assert.Equal(
            new[]
            {
                "切り出し範囲を全体に戻す", "余韻の変更", "立ち上がりの変更", "鳴らし方の変更", "鳴らし方の変更", "元の音の高さの変更",
                "ループをオフ", "ループをオン", "ループ終了位置の変更", "ループ開始位置の変更", "鳴らし終わる位置の変更",
            },
            vm.History.UndoNames.Select(n => n["パッド 1：".Length..]));
    }

    [Fact]
    public void U_SP_07_別のパッドの操作を戻すとそのパッドを選ぶ()
    {
        SamplerViewModel vm = Create();
        Load(vm, _s, "a.wav");
        vm.SelectedPadIndex = 5;
        vm.History.Undo();
        Assert.Equal(0, vm.SelectedPadIndex);
        Assert.False(vm.Pads[0].HasSample);
    }

    [Fact]
    public void U_SP_08_キットを開く_新しいキットにすると履歴は消える()
    {
        SamplerViewModel vm = Create();
        Load(vm, _s, "a.wav");
        vm.KitName = "k";
        vm.SaveKitCommand.Execute(null);
        Assert.True(vm.History.CanUndo);
        vm.NewKitCommand.Execute(null);
        Assert.False(vm.History.CanUndo);

        Load(vm, _s, "a.wav");
        _s.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.SelectedKitName = "k";
        vm.LoadKitCommand.Execute(null);
        Assert.False(vm.History.CanUndo);
    }

    [Fact]
    public void U_SP_09_戻すと変更ありになる()
    {
        SamplerViewModel vm = Create();
        Load(vm, _s, "a.wav");
        vm.KitName = "k";
        vm.SaveKitCommand.Execute(null);
        Assert.False(vm.IsDirty);
        vm.History.Undo();
        Assert.True(vm.IsDirty);
    }

    // ===== Issue #188：パッドの入れ替え・コピー・貼り付けと、パッドごとの調整（仕様書 3.8） =====

    private SamplerViewModel CreateTwo()
    {
        SamplerViewModel vm = Create();
        Load(vm, _s, "a.wav", "b.wav");    // パッド 1 に a（0.1 秒）、パッド 2 に b（0.2 秒）
        vm.History.Clear();
        return vm;
    }

    private void StartRecording(SamplerViewModel vm)
    {
        _s.AudioInput.ActualFormat = NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(48000, 1);
        vm.RecordCommand.Execute(null);
        Assert.True(vm.IsRecording);
    }

    [Fact]
    public void SP188_01_入れ替えると中身と設定が入れ替わり_入れ替え先を選び_1回で戻せる()
    {
        SamplerViewModel vm = CreateTwo();
        vm.Pan = -1;    // パッド 1 の設定も一緒に動く
        vm.History.Clear();
        Assert.True(vm.SwapPads(0, 1));
        Assert.Equal("b", vm.Pads[0].Name);
        Assert.Equal("a", vm.Pads[1].Name);
        Assert.Equal(1, vm.SelectedPadIndex);
        Assert.Equal(-1, vm.Pan);
        Assert.Equal(0.2, _engine.GetPad(0)!.Buffer.Duration.TotalSeconds, 3);
        Assert.Equal(new[] { "パッド 1 と 2 の入れ替え" }, vm.History.UndoNames);
        Assert.True(vm.IsDirty);
        Assert.Contains("パッド 1 と 2 を入れ替えました", _s.Status.Messages);

        vm.History.Undo();
        Assert.Equal("a", vm.Pads[0].Name);
        Assert.Equal("b", vm.Pads[1].Name);

        // 空のパッドとの入れ替え＝移動
        Assert.True(vm.SwapPads(1, 5));
        Assert.False(vm.Pads[1].HasSample);
        Assert.Equal("b", vm.Pads[5].Name);
    }

    // 判定 書き換えられない（録音中 || 範囲外 || 範囲外 || 同じパッド） || 中身が同じ。MCC は仕様書 3.8
    [Theory]
    [InlineData(false, 0, 1, true)]     // すべて満たす
    [InlineData(true, 0, 1, false)]     // 録音中
    [InlineData(false, -1, 1, false)]   // 入れ替え元が範囲外
    [InlineData(false, 0, 16, false)]   // 入れ替え先が範囲外
    [InlineData(false, 1, 1, false)]    // 同じパッド
    [InlineData(false, 3, 4, false)]    // どちらも空（中身が同じ）
    public void SP188_02_入れ替えられない条件(bool recording, int from, int to, bool expected)
    {
        SamplerViewModel vm = CreateTwo();
        if (recording)
        {
            StartRecording(vm);
        }

        int undoCount = vm.History.UndoNames.Count;
        Assert.Equal(expected, vm.SwapPads(from, to));
        Assert.Equal(expected ? undoCount + 1 : undoCount, vm.History.UndoNames.Count);
    }

    [Fact]
    public void SP188_03_写すと写し先が同じ中身になり_写し先を選ぶ()
    {
        SamplerViewModel vm = CreateTwo();
        Assert.True(vm.CopyPadTo(0, 7));
        Assert.Equal("a", vm.Pads[7].Name);
        Assert.Equal("a", vm.Pads[0].Name);
        Assert.Equal(7, vm.SelectedPadIndex);
        Assert.Equal(new[] { "パッド 8：パッド 1 からコピー" }, vm.History.UndoNames);
        Assert.Contains("パッド 1 をパッド 8 へコピーしました", _s.Status.Messages);
    }

    // 判定 書き換えられない || 写し元が空 || 中身が同じ
    [Theory]
    [InlineData(false, 0, 1, true)]     // (偽,偽,偽) 写す
    [InlineData(true, 0, 1, false)]     // (真,－,－) 録音中
    [InlineData(false, 0, 0, false)]    // (真,－,－) 同じパッド
    [InlineData(false, 5, 0, false)]    // (偽,真,－) 空のパッドからは写さない
    [InlineData(false, 0, 2, true)]     // 空のパッドへ写す
    public void SP188_04_写せない条件(bool recording, int from, int to, bool expected)
    {
        SamplerViewModel vm = CreateTwo();
        if (recording)
        {
            StartRecording(vm);
        }

        Assert.Equal(expected, vm.CopyPadTo(from, to));
    }

    [Fact]
    public void SP188_05_同じ中身へ写しても何もしない()
    {
        SamplerViewModel vm = CreateTwo();
        Assert.True(vm.CopyPadTo(0, 1));
        Assert.False(vm.CopyPadTo(0, 1));      // (偽,偽,真)
        Assert.False(vm.SwapPads(0, 1));       // 入れ替えも中身が同じなら何もしない
    }

    [Theory]
    [InlineData(false, 0, 1)]
    [InlineData(true, 0, 1)]
    public void SP188_06_ドラッグはCtrlなら写し_なければ入れ替える(bool copy, int from, int to)
    {
        SamplerViewModel vm = CreateTwo();
        Assert.True(vm.DropPad(from, to, copy));
        Assert.Equal("a", vm.Pads[to].Name);
        Assert.Equal(copy ? "a" : "b", vm.Pads[from].Name);
    }

    [Fact]
    public void SP188_07_コピーして貼り付ける_貼り付け先を選ぶ()
    {
        SamplerViewModel vm = CreateTwo();
        Assert.False(vm.HasCopiedPad);
        Assert.False(vm.PastePad(3));          // 覚えたものがない
        Assert.False(vm.CopyPad(5));           // 空のパッド
        Assert.False(vm.CopyPad(-1));          // 範囲外
        Assert.False(vm.CopyPad(16));
        Assert.False(vm.HasCopiedPad);

        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.True(vm.CopyPad(1));
        Assert.True(vm.HasCopiedPad);
        Assert.Contains(nameof(SamplerViewModel.HasCopiedPad), changed);
        Assert.Contains("パッド 2 をコピーしました", _s.Status.Messages);

        Assert.True(vm.PastePad(3));
        Assert.Equal("b", vm.Pads[3].Name);
        Assert.Equal(3, vm.SelectedPadIndex);
        Assert.Equal("パッド 4：貼り付け", vm.History.UndoName);
        Assert.False(vm.PastePad(3));          // 中身が同じ
        Assert.False(vm.PastePad(16));         // 範囲外
        Assert.False(vm.PastePad(-1));

        // 選択中のパッドへ貼り付けても表示を更新する
        vm.SelectedPadIndex = 0;
        Assert.True(vm.PastePad(0));
        Assert.Equal("b", vm.Pads[0].Name);
        Assert.Equal(0, vm.SelectedPadIndex);
        Assert.Equal(0.2, vm.Peaks.Length > 0 ? _engine.GetPad(0)!.Buffer.Duration.TotalSeconds : 0, 3);

        // 録音中は貼り付けない
        StartRecording(vm);
        Assert.False(vm.PastePad(5));
    }

    [Fact]
    public void SP188_08_選択中のパッドと入れ替える()
    {
        SamplerViewModel vm = CreateTwo();
        vm.SelectedPadIndex = 1;
        Assert.True(vm.SwapWithSelected(9));
        Assert.Equal("b", vm.Pads[9].Name);
        Assert.Equal(9, vm.SelectedPadIndex);
        Assert.False(vm.SwapWithSelected(9));   // 自分自身
    }

    // 判定 メニューの各項目：有効な番号 && 音あり／覚えたものあり && 録音中でない／選択中と別 && 録音中でない
    [Fact]
    public void SP188_09_右クリックメニューの項目と有効_無効()
    {
        SamplerViewModel vm = CreateTwo();
        IReadOnlyList<PadMenuItem> empty = vm.BuildPadMenu(5);
        Assert.Equal(new[] { "コピー", "ここに貼り付け", "選択中のパッド（1）と入れ替え" }, empty.Select(i => i.Header));
        Assert.Equal(new[] { false, false, true }, empty.Select(i => i.IsEnabled));

        IReadOnlyList<PadMenuItem> selected = vm.BuildPadMenu(0);
        Assert.Equal(new[] { true, false, false }, selected.Select(i => i.IsEnabled));

        selected[0].Run();                       // コピー
        Assert.True(vm.HasCopiedPad);
        Assert.Equal(new[] { false, true, true }, vm.BuildPadMenu(5).Select(i => i.IsEnabled));

        vm.BuildPadMenu(5)[1].Run();             // 貼り付け
        Assert.Equal("a", vm.Pads[5].Name);
        Assert.Equal(5, vm.SelectedPadIndex);

        vm.BuildPadMenu(1)[2].Run();             // 選択中（6）と入れ替え
        Assert.Equal("b", vm.Pads[5].Name);
        Assert.Equal("a", vm.Pads[1].Name);

        // 範囲外はすべて無効
        Assert.All(vm.BuildPadMenu(16), i => Assert.False(i.IsEnabled));
        Assert.All(vm.BuildPadMenu(-1), i => Assert.False(i.IsEnabled));

        // 録音中は貼り付けと入れ替えを止める（コピーは中身を変えないので選べる）
        StartRecording(vm);
        Assert.Equal(new[] { true, false, false }, vm.BuildPadMenu(5).Select(i => i.IsEnabled));
    }

    [Fact]
    public void SP188_10_パン_音程_微調整_組_逆再生を変えると音源に入り_戻せる()
    {
        SamplerViewModel vm = CreateTwo();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.Pan = 0.5;
        vm.Tune = 7;
        vm.FineTune = -30;
        vm.ChokeGroup = 3;
        vm.IsReverse = true;
        Assert.Equal(0.5, vm.Pan, 4);
        Assert.Equal("R50", vm.PanText);
        Assert.Equal(7, vm.Tune);
        Assert.Equal(-30, vm.FineTune);
        Assert.Equal(3, vm.ChokeGroup);
        Assert.True(vm.IsReverse);
        foreach (string name in new[] { "Pan", "PanText", "Tune", "FineTune", "ChokeGroup", "IsReverse" })
        {
            Assert.Contains(name, changed);
        }

        PadSound sound = _engine.GetPad(0)!;
        Assert.Equal(0.5f, sound.Pan, 4);
        Assert.Equal(6.7, sound.Detune, 6);
        Assert.Equal(3, sound.ChokeGroup);
        Assert.True(sound.Reverse);
        Assert.Equal(
            new[] { "パッド 1：逆再生をオン", "パッド 1：同時に鳴らさない組の変更", "パッド 1：微調整の変更", "パッド 1：音程の変更", "パッド 1：パンの変更" },
            vm.History.UndoNames);

        vm.IsReverse = false;
        Assert.Equal("パッド 1：逆再生をオフ", vm.History.UndoName);
        vm.History.Undo(6);
        Assert.Equal(0, vm.Pan);
        Assert.Equal("中央", vm.PanText);
        Assert.Equal(0, vm.Tune);
        Assert.Equal(0, vm.ChokeGroup);

        // 範囲外は丸める
        vm.Tune = 99;
        vm.ChokeGroup = 20;
        Assert.Equal(24, vm.Tune);
        Assert.Equal(8, vm.ChokeGroup);
    }

    [Theory]
    [InlineData(0f, "中央")]
    [InlineData(0.004f, "中央")]
    [InlineData(-0.25f, "L25")]
    [InlineData(1f, "R100")]
    public void SP188_11_パンの表示(float pan, string text)
    {
        Assert.Equal(text, SamplerViewModel.FormatPan(pan));
    }

    [Fact]
    public void SP188_12_組の選択肢はなしと1から8()
    {
        SamplerViewModel vm = Create();
        Assert.Equal(9, vm.ChokeGroupChoices.Count);
        Assert.Equal("なし", vm.ChokeGroupChoices[0]);
        Assert.Equal("組 8", vm.ChokeGroupChoices[8]);
    }
}
