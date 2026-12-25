using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.LogicalTree;
using MusicSoftware.Core.Platform;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Avalonia.Controls;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Tests.Fakes;
using NAudio.Wave;
using static MusicSoftware.Sequencer.ViewModels.ArrangeViewModel;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>
/// アレンジ画面（Issue #160）の Mac 版の部品のテスト。部品は 600×400 で置く。
/// 全体表示の拡大率は 450px ÷ 8 小節（15360 tick）、1 小節 = 56.25px。行は y=62 から 44px ずつ（ルーラー 24・マーカー 18・コード 20 の下）。
/// </summary>
public class ArrangeControlTests
{
    private const long Bar = 1920;
    private const double BarPx = 450.0 / 8;
    private const double Row0 = RulerHeight + MarkerLaneHeight + ChordLaneHeight + 10;

    private static double X(double bars) => HeaderWidth + (bars * BarPx);

    private static (ArrangeControl Control, TestWindow Window) Show(SequencerViewModel? vm, OsKind os = OsKind.Windows)
    {
        var control = new ArrangeControl { DataContext = vm, Os = os };
        var w = new TestWindow(control);
        w.Render();
        return (control, w);
    }

    private static void AddNote(SequencerViewModel vm, int track, long start) =>
        vm.Document.History.Execute(new AddNotesCommand(vm.Document.Project.Tracks[track], new[] { new NoteEvent(start, 480, 60, 100) }));

    [Fact]
    public void ViewModelなしでも描ける_名前は読み上げ用() => Ui.Run(() =>
    {
        (ArrangeControl c, TestWindow w) = Show(null);
        using (w)
        {
            w.Render();
            w.Down(X(1), Row0);       // 何も起きない
            w.Move(X(2), Row0);
            w.Up(X(2), Row0);
            w.Wheel(X(1), Row0, 0, 1);
            c.FollowPlayhead(0);
            Assert.Equal("アレンジ", ArrangeControl.AccessibleName);
        }
    });

    [Fact]
    public void ノート_音声_コード_ループ_ミュートの行を描ける() => Ui.Run(() =>
    {
        using var files = new TestAudioFiles();
        string wav = files.PathOf("a.wav");
        using (var writer = new WaveFileWriter(wav, WaveFormat.CreateIeeeFloatWaveFormat(48000, 2)))
        {
            var samples = new float[48000 * 2];
            for (int i = 24000; i < 48000; i++)
            {
                samples[2 * i] = samples[(2 * i) + 1] = (float)Math.Sin(i * 0.05) * 0.8f;
            }

            writer.WriteSamples(samples, 0, samples.Length);
        }

        SequencerViewModel vm = TestVm.Create();
        AddNote(vm, 0, 0);
        AddNote(vm, 0, 3 * Bar);
        vm.AddAudioTracks(new[] { new AudioTrackSource("声", wav), new AudioTrackSource("ない", files.PathOf("missing.wav")) });
        vm.AddTrackCommand.Execute(null);
        vm.Tracks[^1].Mute = true;
        vm.Document.Project.ChordTrack.Add(new ChordRegion(0, Bar, "Am7"));
        vm.Document.Project.ChordTrack.Add(new ChordRegion(20 * Bar, Bar, "G"));   // 見えない所
        vm.Document.Project.Loop.Enabled = true;
        vm.Document.Project.Loop.EndTick = 2 * Bar;
        vm.Arrange.Invalidate();
        (ArrangeControl c, TestWindow w) = Show(vm);
        using (w)
        {
            w.Render();
            vm.Document.Project.Loop.Enabled = false;     // ループが無効でもルーラーに薄く出す
            vm.Arrange.ZoomAt(8, 0);                     // 拡大して小節線・帯の一部だけ見える
            w.Render();
            vm.Arrange.ZoomAt(1e-6, 0);                  // 小さくして小節線を間引く
            w.Render();
            vm.Arrange.TopOffset = 1e6;                  // 下へスクロールして上の行を見えなくする
            w.Render();
            Assert.True(vm.Arrange.TopOffset >= 0);
        }
    });

    [Fact]
    public void 見えない行_帯_コードは飛ばし_ドラムと見つからない音声も描ける_読み上げの名前() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        SequencerProject project = vm.Document.Project;
        project.Tracks.Add(new SequencerTrack { Name = "ドラム", IsDrum = true });
        var audio = new SequencerTrack { Name = "歌", Kind = TrackKind.Audio };
        audio.Clips.Add(new AudioClipRegion("/どこにもない/a.wav", 2 * Bar, 1.0));
        project.Tracks.Add(audio);
        for (int i = 0; i < 10; i++)
        {
            project.Tracks.Add(new SequencerTrack());
        }

        project.Tracks[0].Notes.Add(new NoteEvent(0, 100, 60, 100));            // 左の外に出す帯
        project.Tracks[0].Notes.Add(new NoteEvent(7 * Bar, 100, 60, 100));      // 右の外に出す帯
        project.ChordTrack.Add(new ChordRegion(0, Bar, "C"));                  // 左の外に出すコード
        project.Loop.StartTick = project.Loop.EndTick = Bar;                    // 長さ 0 のループは描かない
        vm.Arrange.Invalidate();
        (ArrangeControl c, TestWindow w) = Show(vm);
        using (w)
        {
            vm.Arrange.ZoomAt(8, 0);
            vm.Arrange.ScrollTick = 3 * Bar;     // 1 小節目は左の外、8 小節目は右の外
            vm.Arrange.TopOffset = RowHeight * 2;    // 1 行目は上の外、下の行は下の外
            w.Render();
            Assert.Equal("アレンジ", global::Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(c).GetName());
            c.DataContext = null;                // 外しても描ける
            w.Render();
        }
    });

    [Fact]
    public void ルーラー_クリックで再生位置_ドラッグで動かす_Shiftドラッグでループ範囲() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        (_, TestWindow w) = Show(vm);
        using (w)
        {
            w.Down(X(2), 10);
            Assert.Equal(2 * Bar, vm.PositionTick);
            w.Move(X(3), 10);
            Assert.Equal(3 * Bar, vm.PositionTick);
            w.Up(X(3), 10);
            w.Move(X(4), 10);                                    // 離した後は動かない
            Assert.Equal(3 * Bar, vm.PositionTick);

            w.Down(X(1), 10, MouseButton.Left, RawInputModifiers.Shift);
            Assert.Equal(3 * Bar, vm.PositionTick);              // Shift では再生位置を動かさない
            w.Move(X(2), 10, RawInputModifiers.Shift);
            Assert.Equal(3 * Bar, vm.PositionTick);
            w.Up(X(5), 10, MouseButton.Left, RawInputModifiers.Shift);
            Assert.True(vm.Document.Project.Loop.Enabled);
            Assert.Equal((Bar, 5 * Bar), (vm.Document.Project.Loop.StartTick, vm.Document.Project.Loop.EndTick));
        }
    });

    [Fact]
    public void 行をクリックで選び_帯をダブルクリックでピアノロールを開く_右ボタンと角は何もしない() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        vm.AddTrackCommand.Execute(null);
        AddNote(vm, 1, 2 * Bar);
        vm.SelectedTrack = vm.Tracks[0];
        vm.IsArrangeView = true;
        (_, TestWindow w) = Show(vm);
        using (w)
        {
            w.Down(X(2.5), Row0 + RowHeight, MouseButton.Right);    // 右ボタン
            Assert.Same(vm.Tracks[0], vm.SelectedTrack);
            w.Down(10, 10);                                          // 左上の角
            w.Up(10, 10);
            Assert.Same(vm.Tracks[0], vm.SelectedTrack);

            w.Down(20, Row0 + RowHeight);                            // 行の頭
            w.Up(20, Row0 + RowHeight);
            Assert.Same(vm.Tracks[1], vm.SelectedTrack);
            Assert.True(vm.IsArrangeView);

            vm.SelectedTrack = vm.Tracks[0];
            w.Down(X(0.5), Row0 + RowHeight);                        // 帯のない所でダブルクリック：選ぶだけ
            w.Up(X(0.5), Row0 + RowHeight);
            w.Down(X(0.5), Row0 + RowHeight);
            w.Up(X(0.5), Row0 + RowHeight);
            Assert.True(vm.IsArrangeView);
            Assert.Same(vm.Tracks[1], vm.SelectedTrack);

            w.Move(X(2.5), Row0 + RowHeight);
            w.Down(X(2.5), Row0 + RowHeight);                        // 帯をダブルクリック
            w.Up(X(2.5), Row0 + RowHeight);
            w.Down(X(2.5), Row0 + RowHeight);
            w.Up(X(2.5), Row0 + RowHeight);
            Assert.True(vm.IsPianoRollView);
            Assert.Equal(2 * Bar, vm.PianoRoll.ScrollTick);
        }
    });

    [Fact]
    public void コードトラックのクリックでコードを選ぶ() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        vm.Document.Project.ChordTrack.Add(new ChordRegion(Bar, Bar, "F"));
        (_, TestWindow w) = Show(vm);
        using (w)
        {
            w.Down(X(1.5), ChordLaneTop + 5);
            w.Up(X(1.5), ChordLaneTop + 5);
            Assert.Equal("F", vm.Accompaniment.SelectedRegion?.Name);
        }
    });

    [Fact]
    public void ホイール_MacはコマンドキーでCtrlの代わりに拡大_Shiftで横() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        (_, TestWindow w) = Show(vm, OsKind.MacOS);
        using (w)
        {
            double fit = vm.Arrange.PixelsPerTick;
            w.Wheel(X(1), Row0, 0, 1, RawInputModifiers.Control);   // Mac では Ctrl は拡大にならない（縦のスクロール）
            Assert.Equal(fit, vm.Arrange.PixelsPerTick, 9);
            w.Wheel(X(1), Row0, 0, 1, RawInputModifiers.Meta);
            Assert.Equal(fit * 1.25, vm.Arrange.PixelsPerTick, 9);
            w.Wheel(X(1), Row0, 0, -1, RawInputModifiers.Shift);
            Assert.True(vm.Arrange.ScrollTick > 0);
            w.Wheel(X(1), Row0, 0, 0);                               // 量 0：何もしない
        }
    });

    [Fact]
    public void 再生位置の追従_見えていれば描き直すだけ_外ならスクロール() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        (ArrangeControl c, TestWindow w) = Show(vm);
        using (w)
        {
            vm.Arrange.ZoomAt(4, 0);
            c.FollowPlayhead(0);
            Assert.Equal(0, vm.Arrange.ScrollTick);
            c.FollowPlayhead(6 * Bar);
            Assert.Equal(vm.Arrange.MaxScrollTick, vm.Arrange.ScrollTick, 6);
        }
    });

    [Fact]
    public void ViewModelを替えると前の通知を外す() => Ui.Run(() =>
    {
        SequencerViewModel first = TestVm.Create();
        SequencerViewModel second = TestVm.Create();
        (ArrangeControl c, TestWindow w) = Show(first);
        using (w)
        {
            int changed = 0;
            c.ViewChanged += (_, _) => changed++;
            c.DataContext = second;
            changed = 0;
            first.Arrange.Invalidate();
            Assert.Equal(0, changed);
            second.Arrange.Invalidate();
            Assert.Equal(1, changed);
        }
    });
}

/// <summary>シーケンサー画面にアレンジ表示を置いたときのテスト。</summary>
public class SequencerArrangeViewTests
{
    [Fact]
    public void スクロールバーの範囲() => Ui.Run(() =>
    {
        var doc = new SequencerDocument();
        for (int i = 0; i < 5; i++)
        {
            doc.Project.Tracks.Add(new SequencerTrack());
        }

        var arrange = new ArrangeViewModel(doc);
        arrange.SetViewSize(HeaderWidth + 768, RowsTop + 60);
        arrange.ZoomAt(4, 0);
        ScrollRange h = SequencerView.ArrangeHorizontalRange(arrange);
        Assert.Equal(new ScrollRange(6 * 1920, 2 * 1920, 2 * 1920 * 0.9, 2 * 1920 / 16.0, 0), h);
        ScrollRange v = SequencerView.ArrangeVerticalRange(arrange);
        Assert.Equal(new ScrollRange((6 * RowHeight) - 60, 60, RowHeight, RowHeight, 0), v);  // ページ送りは最低 1 行
        arrange.SetViewSize(HeaderWidth + 768, RowsTop + 300);
        Assert.Equal(300 - RowHeight, SequencerView.ArrangeVerticalRange(arrange).LargeChange);
        Assert.Throws<ArgumentNullException>(() => SequencerView.ArrangeHorizontalRange(null!));
        Assert.Throws<ArgumentNullException>(() => SequencerView.ArrangeVerticalRange(null!));
    });

    [Fact]
    public void アレンジに切り替えると描け_スクロールバーと合い_再生中は追従する() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        for (int i = 0; i < 20; i++)
        {
            vm.AddTrackCommand.Execute(null);
        }

        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1280, 720);
        w.Render();
        vm.IsArrangeView = true;
        w.Render();
        Assert.True(view.FindControl<DockPanel>("ArrangeArea")!.IsVisible);
        Assert.False(view.FindControl<Grid>("RollArea")!.IsVisible);
        Assert.Equal("sequencer.arrange", MusicSoftware.Shared.Avalonia.Controls.CoachMark.GetId(view.FindControl<RadioButton>("ArrangeRadio")!));

        ScrollBar h = view.FindControl<ScrollBar>("ArrangeHorizontalBar")!;
        ScrollBar v = view.FindControl<ScrollBar>("ArrangeVerticalBar")!;
        vm.Arrange.ZoomAt(4, 0);
        Assert.Equal(vm.Arrange.MaxScrollTick, h.Maximum, 6);
        h.Value = 1920;
        Assert.Equal(1920, vm.Arrange.ScrollTick, 6);
        Assert.True(v.Maximum > 0);
        v.Value = RowHeight;
        Assert.Equal(RowHeight, vm.Arrange.TopOffset);

        // 全体を表示のボタン
        Button fit = view.GetLogicalDescendants().OfType<Button>().First(b => b.Content as string == "全体を表示");
        fit.Command!.Execute(null);
        Assert.True(vm.Arrange.IsFitToWidth);
        Assert.Equal(0, h.Value);

        // 再生中はタイマーで追従し、止めたら描き直す
        vm.Arrange.ZoomAt(4, 0);
        vm.Player.Start(10 * 1920);
        view.OnTick();
        Assert.True(vm.Arrange.ScrollTick > 0);
        vm.Player.Stop();
        view.OnTick();
        vm.IsPianoRollView = true;
        view.OnTick();
        w.Render();
    });
}
