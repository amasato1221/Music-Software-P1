using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Services;
using MusicSoftware.Shared.Avalonia.Controls;
using MusicSoftware.Shared.Avalonia.Modes;
using MusicSoftware.Synth.Avalonia.Controls;
using MusicSoftware.Synth.Avalonia.Views;
using MusicSoftware.Synth.Engine;
using MusicSoftware.Synth.Presets;
using MusicSoftware.Synth.Tests.Fakes;
using MusicSoftware.Synth.ViewModels;

namespace MusicSoftware.Synth.Avalonia.Tests;

/// <summary>シンセサイザーの画面（Avalonia 版）と、モードの作成のテスト。番号はテスト仕様書 5章の表。</summary>
public sealed class SynthViewTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();
    private readonly SynthEngine _engine = new();

    public void Dispose() => _dir.Dispose();

    private SynthViewModel CreateViewModel() =>
        new(_engine, new PresetRepository(_dir.Path), _s.Dialogs, _s.Status, _s.Dispatcher, _s.MidiInput, null);

    private static List<KnobControl> Knobs(SynthView view) => view.GetLogicalDescendants().OfType<KnobControl>().ToList();

    // ===== モードの作成（SA-01〜SA-05） =====

    [Fact]
    public void SA01_作成_引数のnullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new SynthModeViewFactory((ModeContext)null!));
        Assert.Throws<ArgumentNullException>(() => new SynthModeViewFactory((IModeModule)null!));
    }

    [Fact]
    public void SA02_作成_共通サービスからモードを作りシンセの画面を返す() => Ui.Run(() =>
    {
        var factory = new SynthModeViewFactory(_s.CreateContext());
        using var module = (IDisposable)factory.Module;
        Assert.Equal(ModeIds.Synth, factory.Module.Id);
        Control view = factory.CreateView();
        Assert.IsType<SynthView>(view);
        Assert.Same(factory.Module.ViewModel, view.DataContext);
    });

    [Fact]
    public void SA03_作成_準備中のモードなら準備中の画面() => Ui.Run(() =>
    {
        var factory = new SynthModeViewFactory(new PlaceholderModeModule(ModeIds.Synth, "シンセ", "説明", 1));
        Assert.IsType<PlaceholderView>(factory.CreateView());
    });

    [Fact]
    public void SA04_作成_知らない画面のロジックなら例外() => Ui.Run(() =>
    {
        var factory = new SynthModeViewFactory(new OtherModule());
        Assert.Throws<InvalidOperationException>(() => factory.CreateView());
    });

    [Fact]
    public void SA05_画面_ViewModelのnullは例外_設計用の作成もできる() => Ui.Run(() =>
    {
        Assert.Throws<ArgumentNullException>(() => new SynthView(null!));
        var design = new SynthView();
        Assert.Null(design.DataContext);
        Assert.False(design.IsScopeRunning);
    });

    // ===== 画面の表示とバインディング（SA-06〜SA-12） =====

    [Fact]
    public void SA06_表示_各欄とつまみが出て描ける() => Ui.Run(() =>
    {
        SynthViewModel vm = CreateViewModel();
        var view = new SynthView(vm);
        using var w = new TestWindow(view);
        // ユニゾン・エフェクトの欄を足して8欄、つまみは 22＋ユニゾン3＋エフェクト9（Issue #187）
        Assert.Equal(8, view.Pager.Sections.Count);
        Assert.Equal(34, Knobs(view).Count);
        Assert.Equal(BuiltInPresets.DefaultName, view.PresetBox.SelectedItem);
        Assert.Equal(vm.Octave.ToString(), view.OctaveText.Text);
        Assert.Equal(vm.KeyboardLowestNote, view.PianoKeys.LowestNote);
        Assert.Equal(3, view.PianoKeys.OctaveCount);
        // VST3 楽器は使えないので、灰色の欄と理由を出す（Issue #124）
        Assert.True(view.FindControl<StackPanel>("Vst3UnavailableRow")!.IsVisible);
        w.Render();
    });

    /// <summary>VST3 楽器の欄の IsVisible（!ShowPlugin）の真・偽。ShowPlugin は Plugin なし／使えない／使えるの3通り</summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void SA24_表示_VST3楽器が使えないときは灰色の欄と理由を出す(bool? hostAvailable, bool expectedVisible) => Ui.Run(() =>
    {
        SynthPluginViewModel? plugin = hostAvailable is bool available
            ? new SynthPluginViewModel(new FakeVst3Host { IsAvailable = available }, _ => null!, _s.Status, null)
            : null;
        var vm = new SynthViewModel(_engine, new PresetRepository(_dir.Path), _s.Dialogs, _s.Status, _s.Dispatcher, _s.MidiInput, null, plugin);
        var view = new SynthView(vm);
        using var w = new TestWindow(view);
        StackPanel row = view.FindControl<StackPanel>("Vst3UnavailableRow")!;
        Assert.Equal(expectedVisible, row.IsVisible);

        // 理由はツールチップと注記で出し、選択欄とボタンは押せない
        Assert.Equal(PlatformLimitNotice.Vst3, ToolTip.GetTip(row));
        Assert.True(ToolTip.GetShowOnDisabled(row));
        List<Control> parts = row.GetLogicalDescendants().OfType<Control>().ToList();
        Assert.Contains(parts, c => c is TextBlock { Text: "VST3 楽器" });
        Assert.Contains(parts, c => c is TextBlock { Text: PlatformLimitNotice.ShortNote });
        Assert.All(parts.Where(c => c is ComboBox or Button), c => Assert.False(c.IsEffectivelyEnabled));
        w.Render();
    });

    [Fact]
    public void SA07_表示_編集中の印は変更したときだけ出る() => Ui.Run(() =>
    {
        SynthViewModel vm = CreateViewModel();
        var view = new SynthView(vm);
        using var w = new TestWindow(view);
        Assert.False(view.ModifiedMark.IsVisible);
        vm.MasterVolume = 0.1;
        TestWindow.Flush();
        Assert.True(vm.IsModified);
        Assert.True(view.ModifiedMark.IsVisible);
    });

    [Fact]
    public void SA08_操作_オクターブのボタンで上げ下げする() => Ui.Run(() =>
    {
        SynthViewModel vm = CreateViewModel();
        var view = new SynthView(vm);
        using var w = new TestWindow(view);
        int before = vm.Octave;
        w.Click(view.OctaveUpButton);
        Assert.Equal(before + 1, vm.Octave);
        Assert.Equal((before + 1).ToString(), view.OctaveText.Text);
        Assert.Equal(vm.KeyboardLowestNote, view.PianoKeys.LowestNote);
        w.Click(view.OctaveDownButton);
        Assert.Equal(before, vm.Octave);
    });

    // 条件 ChordEnabled（コードの選択欄の IsEnabled）
    [Fact]
    public void SA09_操作_コード演奏のオンオフで選択欄が使える_選ぶとViewModelへ入る() => Ui.Run(() =>
    {
        SynthViewModel vm = CreateViewModel();
        var view = new SynthView(vm);
        using var w = new TestWindow(view);
        Assert.False(vm.ChordEnabled);
        Assert.False(view.ChordTypeBox.IsEnabled);
        Assert.False(view.ChordInversionBox.IsEnabled);

        view.ChordCheck.IsChecked = true;
        TestWindow.Flush();
        Assert.True(vm.ChordEnabled);
        Assert.True(view.ChordTypeBox.IsEnabled);
        Assert.True(view.ChordInversionBox.IsEnabled);

        view.ChordTypeBox.SelectedIndex = 2;
        view.ChordInversionBox.SelectedIndex = 1;
        TestWindow.Flush();
        Assert.Equal(SynthViewModel.ChordTypeChoices[2].Value, vm.ChordType);
        Assert.Equal(SynthViewModel.ChordInversions[1].Value, vm.ChordInversion);
    });

    [Fact]
    public void SA10_操作_つまみと選択欄の変更がViewModelへ入り_ViewModelの変更がつまみに出る() => Ui.Run(() =>
    {
        SynthViewModel vm = CreateViewModel();
        var view = new SynthView(vm);
        using var w = new TestWindow(view);
        List<KnobControl> knobs = Knobs(view);

        // 1つ目は OSC2 の音程（-24～24、整数）、3つ目はミックス
        knobs[0].Value = 5;
        knobs[2].Value = 0.25;
        TestWindow.Flush();
        Assert.Equal(5, vm.Osc2Semitone);
        Assert.Equal(0.25, vm.OscMix, 3);

        vm.MasterVolume = 0.33;
        TestWindow.Flush();
        Assert.Equal(0.33, knobs[^1].Value, 3);

        // 選択欄（波形・フィルター・発音・LFO・アルペジエーター）
        List<ComboBox> combos = view.Pager.GetLogicalDescendants().OfType<ComboBox>().ToList();
        Assert.Equal(8, combos.Count);
        combos[0].SelectedIndex = 1;
        TestWindow.Flush();
        Assert.Equal(SynthViewModel.OscWaveforms[1].Value, vm.Osc1Waveform);

        // アルペジエーターのチェック
        CheckBox arp = view.Pager.GetLogicalDescendants().OfType<CheckBox>().Single(c => Equals(c.Content, "アルペジエーターを使う"));
        arp.IsChecked = true;
        TestWindow.Flush();
        Assert.True(vm.ArpEnabled);
    });

    [Fact]
    public void SA25_操作_ユニゾンとエフェクトのつまみ_使うのチェックでつまみが押せるようになる() => Ui.Run(() =>
    {
        SynthViewModel vm = CreateViewModel();
        var view = new SynthView(vm);
        using var w = new TestWindow(view);
        List<KnobControl> knobs = Knobs(view);
        KnobControl Knob(string name) => knobs.Single(k => AutomationProperties.GetName(k) == name);

        Knob("ユニゾンの重ねる数").Value = 4;
        Knob("ユニゾンのデチューン").Value = 35;
        Knob("ユニゾンの広がり").Value = 0.75;
        TestWindow.Flush();
        Assert.Equal((4, 35.0, 0.75), (vm.UnisonVoices, vm.UnisonDetune, vm.UnisonSpread));

        List<CheckBox> checks = view.Pager.GetLogicalDescendants().OfType<CheckBox>().ToList();
        CheckBox Check(string text) => checks.Single(c => Equals(c.Content, text));
        foreach ((string text, string knob) in new[] { ("コーラス", "コーラスのミックス"), ("ディレイ", "ディレイの時間"), ("リバーブ", "リバーブの残響時間") })
        {
            // 使わないあいだはつまみを押せない
            Assert.False(Knob(knob).IsEffectivelyEnabled);
            Check(text).IsChecked = true;
            TestWindow.Flush();
            Assert.True(Knob(knob).IsEffectivelyEnabled);
        }

        Assert.True(vm.ChorusEnabled && vm.DelayEnabled && vm.ReverbEnabled);
        Knob("コーラスのミックス").Value = 70;
        Knob("ディレイの時間").Value = 500;
        Knob("リバーブの残響時間").Value = 3;
        TestWindow.Flush();
        Assert.Equal((70.0, 500.0, 3.0), (vm.ChorusMix, vm.DelayTime, vm.ReverbDecay));

        vm.ReverbMix = 40;
        TestWindow.Flush();
        Assert.Equal(40, Knob("リバーブのミックス").Value, 3);
        w.Render();
    });

    [Fact]
    public void SA26_操作_演奏を残す_音を録る_送るのボタン() => Ui.Run(() =>
    {
        string folder = System.IO.Path.Combine(_dir.Path, "rec");
        var send = new SynthSendTargets(new TrackImportSinkProxy(), SynthSendTargets.None().Navigator, new AudioSendService(), folder);
        var vm = new SynthViewModel(_engine, new PresetRepository(_dir.Path), _s.Dialogs, _s.Status, _s.Dispatcher, _s.MidiInput, null, null, send);
        var view = new SynthView(vm);
        using var w = new TestWindow(view);
        Button keep = view.KeepPhraseButton;
        Button record = view.RecordButton;
        Button sendButton = view.SendButton;

        // シーケンサーがないので「演奏を残す」は押せない。まだ録っていないので「送る ▾」も押せない
        Assert.False(keep.IsEffectivelyEnabled);
        Assert.False(sendButton.IsEffectivelyEnabled);
        Assert.Equal("⏺ 音を録る", record.Content);

        record.Command!.Execute(null);
        TestWindow.Flush();
        Assert.Equal("■ 録音を止める", record.Content);
        _engine.SetPatch(new SynthPatch { AmpAttack = 0.001 });
        vm.PressKey(60);
        _engine.Read(new float[9600]);
        record.Command.Execute(null);
        TestWindow.Flush();
        Assert.Equal("⏺ 音を録る", record.Content);
        Assert.True(sendButton.IsEffectivelyEnabled);

        // 送り先がないときは選べない項目を1つ出す
        ContextMenu menu = view.OpenSendMenu();
        MenuItem item = Assert.Single(menu.Items.OfType<MenuItem>());
        Assert.Equal(AudioSendService.NoTargetLabel, item.Header);
        menu.Close();
        w.Render();
    });

    [Fact]
    public void SA11_操作_プリセットを選ぶと読み込み_削除は組み込みでは押せない() => Ui.Run(() =>
    {
        SynthViewModel vm = CreateViewModel();
        var view = new SynthView(vm);
        using var w = new TestWindow(view);
        Assert.False(view.DeleteButton.IsEffectivelyEnabled);
        string other = vm.PresetNames.First(n => n != vm.SelectedPreset);
        view.PresetBox.SelectedItem = other;
        TestWindow.Flush();
        Assert.Equal(other, vm.SelectedPreset);
    });

    [Fact]
    public void SA12_操作_画面の鍵盤を押すと鳴り_離すと止まる() => Ui.Run(() =>
    {
        SynthViewModel vm = CreateViewModel();
        var view = new SynthView(vm);
        using var w = new TestWindow(view);
        // 一番左の白鍵の下の方を押す
        var p = w.At(view.PianoKeys, 5, view.PianoKeys.Bounds.Height - 5);
        w.Down(p);
        Assert.Contains(vm.KeyboardLowestNote, vm.PressedNotes);
        w.Up(p);
        Assert.DoesNotContain(vm.KeyboardLowestNote, vm.PressedNotes);
    });

    // ===== オシロスコープとプリセット名の入力（SA-13〜SA-14） =====

    // 条件 表示中か（画面に出たら開始、外したら停止）
    [Fact]
    public void SA13_オシロスコープ_表示中だけ更新する() => Ui.Run(() =>
    {
        SynthViewModel vm = CreateViewModel();
        var view = new SynthView(vm);
        Assert.False(view.IsScopeRunning);
        using var w = new TestWindow(view);
        Assert.True(view.IsScopeRunning);
        Assert.Equal(TimeSpan.FromMilliseconds(33), SynthView.ScopeInterval);

        float[] before = vm.ScopeSamples;
        view.TickScope();
        TestWindow.Flush();
        Assert.NotSame(before, vm.ScopeSamples);
        Assert.Same(vm.ScopeSamples, view.Scope.Samples);
        w.Render();

        w.Window.Content = null;
        TestWindow.Flush();
        Assert.False(view.IsScopeRunning);
    });

    [Fact]
    public void SA14_保存_プリセット名を聞く画面を出し_OKで保存する() => Ui.Run(() =>
    {
        SynthViewModel vm = CreateViewModel();
        var view = new SynthView(vm);
        using var w = new TestWindow(view);
        Assert.NotNull(vm.PresetNamePrompt);
        vm.MasterVolume = 0.2;

        // 画面が開いたら名前を入れて OK を押す
        PresetNameWindowTests.WhenOpened(dialog =>
        {
            dialog.NameBox.Text = "画面から保存";
            dialog.OkButton.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        });
        w.Click(view.SaveButton);
        Assert.Contains("画面から保存", vm.PresetNames);
        Assert.Equal("画面から保存", vm.SelectedPreset);
    });

    /// <summary>シンセでも準備中でもない画面のロジックを持つモード。</summary>
    private sealed class OtherModule : IModeModule
    {
        public string Id => "other";

        public string DisplayName => "other";

        public string Description => "other";

        public int Order => 0;

        public bool IsAvailable => true;

        public object ViewModel { get; } = new();

        public void OnActivated()
        {
        }

        public void OnDeactivated()
        {
        }

        public bool HandleKey(KeyInput key) => false;

        public Task<bool> CanCloseAsync() => Task.FromResult(true);

        public void SaveState()
        {
        }

        public void Dispose()
        {
        }
    }
}
