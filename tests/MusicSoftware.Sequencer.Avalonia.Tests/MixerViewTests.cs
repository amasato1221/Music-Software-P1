using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Interactivity;
using Avalonia.Media;
using MusicSoftware.Audio.Effects;
using MusicSoftware.Sequencer.Avalonia.Controls;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Sequencer.ViewModels.Mixer;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>ミキサーの画面のテスト。</summary>
public class MixerViewTests
{
    /// <summary>トラック 2 本・バス 1 本のミキサー。</summary>
    private static SequencerViewModel CreateVm()
    {
        SequencerViewModel vm = TestVm.Create();
        vm.AddTrack();
        vm.Mixer.AddBusCommand.Execute(null);
        return vm;
    }

    private static T Find<T>(Control root, Func<T, bool> match)
        where T : Control => root.GetLogicalDescendants().OfType<T>().First(match);

    [Fact]
    public void 帯の色はトラックバスマスターで変わる()
    {
        MixerViewModel mixer = CreateVm().Mixer;
        MixerStripViewModel track = mixer.Strips.First(s => s.IsTrack && s.Index == 1);
        MixerStripViewModel bus = mixer.Strips.First(s => s.IsBus);
        MixerStripViewModel master = mixer.Master;

        Assert.Same(ThemeBrushes.SurfaceRaised, MixerStripColors.BackgroundFor(bus));
        Assert.Same(ThemeBrushes.Surface, MixerStripColors.BackgroundFor(track));
        Assert.Same(ThemeBrushes.Surface, MixerStripColors.BackgroundFor(null));

        Assert.Same(Brushes.Transparent, MixerStripColors.NameBackgroundFor(null));
        Assert.Same(ThemeBrushes.Bus, MixerStripColors.NameBackgroundFor(bus));
        Assert.Same(ThemeBrushes.Master, MixerStripColors.NameBackgroundFor(master));
        Assert.Same(TrackColorConverter.BrushFor(1, TrackColorShade.Strip), MixerStripColors.NameBackgroundFor(track));

        Assert.Same(ThemeBrushes.Text, MixerStripColors.NameForegroundFor(null));
        Assert.Same(TrackColorConverter.BrushFor(1, TrackColorShade.Text), MixerStripColors.NameForegroundFor(track));
        Assert.Same(ThemeBrushes.TextOnLight, MixerStripColors.NameForegroundFor(bus));
        Assert.Same(ThemeBrushes.TextOnLight, MixerStripColors.NameForegroundFor(master));

        // バインディング用の変換も同じ色
        Assert.Same(ThemeBrushes.Bus, MixerStripColors.NameBackground.Convert(bus, typeof(IBrush), null, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void エフェクトのメニューは種類を並べ選ぶと加える()
    {
        SequencerViewModel vm = CreateVm();
        MixerStripViewModel strip = vm.Mixer.Strips[0];
        IReadOnlyList<MenuEntry> entries = MixerInsertMenu.Build(vm.Mixer, strip);
        Assert.Equal(vm.Mixer.EffectTypes.Select(t => t.Name), entries.Select(e => e.Header));
        Assert.All(entries, e => Assert.True(e.IsEnabled));
        entries[0].Click!();
        Assert.Single(strip.Inserts);

        // 使えるエフェクトがないとき
        var empty = new MixerViewModel(vm.Document, _ => null, Array.Empty<EffectTypeInfo>());
        MenuEntry only = Assert.Single(MixerInsertMenu.Build(empty, empty.Strips[0]));
        Assert.Equal(MixerInsertMenu.EmptyHeader, only.Header);
        Assert.False(only.IsEnabled);
        Assert.Null(only.Click);

        Assert.Throws<ArgumentNullException>(() => MixerInsertMenu.Build(null!, strip));
        Assert.Throws<ArgumentNullException>(() => MixerInsertMenu.Build(vm.Mixer, null!));
    }

    [Fact]
    public void 幅に入る帯の数()
    {
        Assert.Equal(1, MixerView.StripsPerPage(0));
        Assert.Equal(1, MixerView.StripsPerPage(MixerView.StripOuterWidth * 1.9));
        Assert.Equal(3, MixerView.StripsPerPage(MixerView.StripOuterWidth * 3));
    }

    [Fact]
    public void 狭いとページで切り替え広いと全部出す() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm();
        var view = new MixerView { DataContext = vm.Mixer };
        using var w = new TestWindow(view, 400, 700);
        w.Render();
        Assert.True(vm.Mixer.HasPages);
        Assert.True(Find<StackPanel>(view, p => p.Children.OfType<Button>().Any(b => (string?)b.Content == "◀")).IsVisible);

        w.Window.Width = 1400;
        w.Render();
        Assert.False(vm.Mixer.HasPages);

        // 幅 0・ViewModel なしは何もしない
        int perPage = vm.Mixer.StripsPerPage;
        view.ApplyStripsWidth(0);
        Assert.Equal(perPage, vm.Mixer.StripsPerPage);
        view.DataContext = null;
        view.ApplyStripsWidth(200);
        view.DataContext = vm.Mixer;
        w.Render();
    });

    [Fact]
    public void 帯の部品が値とつながる() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm();
        var view = new MixerView { DataContext = vm.Mixer };
        using var w = new TestWindow(view, 1400, 900);
        w.Render();
        MixerStripViewModel track = vm.Mixer.Strips[0];
        MixerStripViewModel bus = vm.Mixer.Strips.First(s => s.IsBus);

        // グループの選択
        ComboBox group = Find<ComboBox>(view, c => c.DataContext == track);
        group.SelectedIndex = 2;
        Assert.Equal(vm.Mixer.GroupChoices[2].Key, track.Group);
        Assert.Equal(vm.Mixer.GroupChoices[2].Value, ((KeyValuePair<int, string>)group.SelectedItem!).Value);

        // バスの名前（確定はフォーカスが外れたとき）・バスにはグループもソロもない
        TextBox name = Find<TextBox>(view, t => t.DataContext == bus);
        Assert.True(name.IsVisible);
        Assert.False(Find<TextBox>(view, t => t.DataContext == track).IsVisible);
        Assert.True(name.Focus());
        name.Text = "リバーブ";
        Assert.NotEqual("リバーブ", bus.BusName);
        Assert.True(group.Focus());
        TestWindow.Flush();
        Assert.Equal("リバーブ", bus.BusName);

        // フェーダー
        Slider fader = Find<Slider>(view, s => s.DataContext == track && s.Orientation == global::Avalonia.Layout.Orientation.Vertical);
        fader.Value = 0.5;
        Assert.Equal(0.5, track.Fader, 6);

        // マスターは右端に出る
        Assert.Same(vm.Mixer.Master, view.FindControl<ContentControl>("MasterHost")!.Content);
    });

    [Fact]
    public void エフェクトを加えてつまみを出し閉じる() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm();
        var view = new MixerView { DataContext = vm.Mixer };
        using var w = new TestWindow(view, 1400, 900);
        w.Render();
        MixerStripViewModel track = vm.Mixer.Strips[0];

        // 「＋エフェクト」でメニューを開き、選ぶと加わる
        Button add = Find<Button>(view, b => (string?)b.Content == "＋エフェクト" && b.DataContext == track);
        add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ContextMenu menu = view.LastInsertMenu!;
        Assert.Equal(vm.Mixer.EffectTypes.Count, menu.Items.Count);
        ((MenuItem)menu.Items[0]!).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        menu.Close();
        InsertSlotViewModel insert = Assert.Single(track.Inserts);
        w.Render();

        // 加えたエフェクトのつまみの欄が出る。閉じる
        Border panel = view.FindControl<Border>("InsertPanel")!;
        Assert.True(panel.IsVisible);
        Button close = view.FindControl<Button>("CloseInsertButton")!;
        Assert.Same(vm.Mixer.CloseInsertCommand, close.Command);
        close.Command!.Execute(null);
        w.Render();
        Assert.False(panel.IsVisible);

        // エフェクト名を押すと、もう一度つまみの欄が出る
        Find<Button>(view, b => b.DataContext == insert && b.Command == insert.SelectCommand).Command!.Execute(null);
        w.Render();
        Assert.True(panel.IsVisible);
        Assert.Same(insert, vm.Mixer.SelectedInsert);
    });

    [Fact]
    public void エフェクトのメニューは帯とViewModelがあるときだけ開く() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm();
        var view = new MixerView();
        using var w = new TestWindow(view);
        view.OpenInsertMenu(view, vm.Mixer.Strips[0]);
        Assert.Null(view.LastInsertMenu);

        // 帯でない部品から呼ばれたときは何もしない
        view.DataContext = vm.Mixer;
        view.OnAddInsertClick(new Button(), new RoutedEventArgs());
        view.OnAddInsertClick(null, new RoutedEventArgs());
        Assert.Null(view.LastInsertMenu);
        view.OnAddInsertClick(new Button { DataContext = vm.Mixer.Strips[0] }, new RoutedEventArgs());
        Assert.NotNull(view.LastInsertMenu);
        view.LastInsertMenu!.Close();
    });

    [Fact]
    public void マスタリング試聴の行はあるときだけ出す() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm();
        Assert.True(vm.Mixer.HasMasteringPreview);
        var view = new MixerView { DataContext = vm.Mixer };
        using (var w = new TestWindow(view, 1400, 900))
        {
            w.Render();
            StackPanel row = view.FindControl<StackPanel>("MasteringRow")!;
            Assert.True(((Control)row.Parent!).IsVisible);
            Assert.Same(vm.Mixer.MasteringPreview, row.DataContext);
            ComboBox character = row.Children.OfType<ComboBox>().First();
            character.SelectedIndex = 1;
            Assert.Same(vm.Mixer.MasteringPreview!.Characters[1], vm.Mixer.MasteringPreview.Character);
        }

        var none = new MixerViewModel(vm.Document, _ => null, Array.Empty<EffectTypeInfo>());
        var view2 = new MixerView { DataContext = none };
        using var w2 = new TestWindow(view2, 1400, 900);
        w2.Render();
        Assert.False(((Control)view2.FindControl<StackPanel>("MasteringRow")!.Parent!).IsVisible);
    });
}
