using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using MusicSoftware.Core.Platform;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Avalonia.Controls;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Tests.Fakes;
using NAudio.Wave;
using static MusicSoftware.Sequencer.Avalonia.Controls.PianoRollLayout;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>
/// 音声トラックの波形の欄のテスト。部品は 600×400 で置く。0.1 ピクセル/tick、テンポ 120 なので
/// 2 秒のクリップ（1920 tick）を 0 に置くと x=56～248。ルーラーは y=0～24。
/// </summary>
public class AudioClipLaneControlTests
{
    private const double ClipY = 100;

    /// <summary>前半が無音、後半が正弦波の 2 秒の WAV を作る。</summary>
    private static string HalfSilent(TestAudioFiles files)
    {
        string path = files.PathOf("half.wav");
        var format = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        using var writer = new WaveFileWriter(path, format);
        var samples = new float[96000 * 2];
        for (int i = 48000; i < 96000; i++)
        {
            float v = (float)Math.Sin(i * 0.05) * 0.8f;
            samples[2 * i] = v;
            samples[(2 * i) + 1] = v;
        }

        writer.WriteSamples(samples, 0, samples.Length);
        return path;
    }

    /// <summary>音声トラックを1つ足して選んだ ViewModel を作る。</summary>
    private static SequencerViewModel CreateVm(TestAudioFiles files)
    {
        SequencerViewModel vm = TestVm.Create();
        AudioTrackAddResult result = vm.AddAudioTracks(new[] { new AudioTrackSource("声", HalfSilent(files)) });
        Assert.Equal(1, result.Added);
        vm.SelectedTrack = vm.Tracks[^1];
        return vm;
    }

    private static (AudioClipLaneControl Lane, TestWindow Window) Show(SequencerViewModel? vm, OsKind os = OsKind.Windows)
    {
        var lane = new AudioClipLaneControl { DataContext = vm, Os = os };
        return (lane, new TestWindow(lane));
    }

    [Fact]
    public void ホイールの操作の分類と量()
    {
        // Ctrl：縦の動きがあれば拡大縮小、なければ何もしない
        Assert.Equal(WheelAction.Zoom, AudioClipLaneControl.ClassifyWheel(true, 0, 1));
        Assert.Equal(WheelAction.None, AudioClipLaneControl.ClassifyWheel(true, 1, 0));

        // Ctrl なし：横・縦のどちらかが動けば横スクロール
        Assert.Equal(WheelAction.ScrollTime, AudioClipLaneControl.ClassifyWheel(false, 1, 0));
        Assert.Equal(WheelAction.ScrollTime, AudioClipLaneControl.ClassifyWheel(false, 0, -1));
        Assert.Equal(WheelAction.None, AudioClipLaneControl.ClassifyWheel(false, 0, 0));

        // 量は縦、縦がなければ横（1 目盛り＝120）
        Assert.Equal(240, AudioClipLaneControl.ScrollAmount(5, 2));
        Assert.Equal(-120, AudioClipLaneControl.ScrollAmount(-1, 0));
    }

    [Fact]
    public void 線の間隔と秒とクリップ名()
    {
        // 拍 480 tick × 0.1 = 48px → 拍、0.01 → 4.8px → 小節
        Assert.Equal(480, AudioClipLaneControl.LineStep(480, 1920, 0.1));
        Assert.Equal(1920, AudioClipLaneControl.LineStep(480, 1920, 0.01));

        var project = new SequencerProject { Tempo = 120 };
        Assert.Equal(60.0 / (120 * project.TicksPerQuarter), AudioClipLaneControl.SecondsPerTick(project), 12);

        Assert.Equal("声", AudioClipLaneControl.ClipLabel("声", false));
        Assert.Equal("声（ファイルが見つかりません）", AudioClipLaneControl.ClipLabel("声", true));
    }

    [Fact]
    public void ViewModelがない狭い低いときは地だけ描き操作しても何もしない() => Ui.Run(() =>
    {
        using var files = new TestAudioFiles();
        var (lane, w) = Show(null);
        using (w)
        {
            w.Render();
            w.Down(100, ClipY);
            w.Move(120, ClipY);
            w.Up(120, ClipY);
            w.Wheel(100, ClipY, 0, 1);
            Assert.False(lane.ShowsMoveCursor);
        }

        SequencerViewModel vm = CreateVm(files);

        // 幅が鍵盤の欄まで（幅が足りない）・高さがルーラーまで（高さが足りない）
        using (var narrow = new TestWindow(new AudioClipLaneControl { DataContext = vm }, KeyWidth, 200))
        {
            narrow.Render();
        }

        using var low = new TestWindow(new AudioClipLaneControl { DataContext = vm }, 600, RulerHeight);
        low.Render();
    });

    [Fact]
    public void クリップと波形とルーラーを描ける() => Ui.Run(() =>
    {
        using var files = new TestAudioFiles();
        SequencerViewModel vm = CreateVm(files);
        SequencerTrack track = vm.Document.SelectedTrack!;

        // 読めないファイルのクリップ（見える範囲）と、見える範囲より右のクリップ
        track.Clips.Add(new AudioClipRegion(files.PathOf("none.wav"), 3840, 1, "なし"));
        track.Clips.Add(new AudioClipRegion(files.PathOf("half.wav"), 192000, 2, "遠く"));
        var (lane, w) = Show(vm);
        using (w)
        {
            vm.AudioClipEditor.MouseDown(100);
            vm.AudioClipEditor.MouseUp();
            Assert.Same(track.Clips[0], vm.AudioClipEditor.Selected);
            vm.Seek(960);
            w.Render();

            // 縮小（小節ごとの線、小節番号を間引く）
            vm.PianoRoll.PixelsPerTick = 0.005;
            w.Render();

            // 少し右へスクロール（クリップの頭が左にはみ出す）
            vm.PianoRoll.PixelsPerTick = 0.1;
            vm.PianoRoll.ScrollTick = 480;
            w.Render();

            // ViewModel を付け替える（前の ViewModel の知らせは受けない）
            lane.DataContext = TestVm.Create();
            w.Render();
            vm.PianoRoll.ScrollTick = 0;
            vm.AudioClipEditor.Invalidate();
        }

        // 音声トラックでないトラックを選んでいる（クリップを描かない）
        vm.SelectedTrack = vm.Tracks[0];
        var (_, w2) = Show(vm);
        using (w2)
        {
            w2.Render();
        }
    });

    [Fact]
    public void ルーラーを押して動かすと再生位置が動く() => Ui.Run(() =>
    {
        using var files = new TestAudioFiles();
        SequencerViewModel vm = CreateVm(files);
        var (_, w) = Show(vm);
        using (w)
        {
            // 左の欄・左ボタン以外は何もしない
            w.Down(10, 10);
            w.Up(10, 10);
            w.Down(KeyWidth + 96, 10, MouseButton.Right);
            w.Up(KeyWidth + 96, 10, MouseButton.Right);
            Assert.Equal(0, vm.PositionTick);

            // x=152 → 960 tick
            w.Down(KeyWidth + 96, 10);
            Assert.Equal(960, vm.PositionTick);
            w.Move(KeyWidth + 192, 10);
            Assert.Equal(1920, vm.PositionTick);

            // 左の欄まで戻しても 0 より前には行かない
            w.Move(0, 10);
            Assert.Equal(0, vm.PositionTick);
            w.Up(0, 10);

            // 離した後は動かしても再生位置は動かない
            w.Move(KeyWidth + 96, 10);
            Assert.Equal(0, vm.PositionTick);
        }
    });

    [Fact]
    public void クリップをドラッグで動かし何もないところでは選択を外す() => Ui.Run(() =>
    {
        using var files = new TestAudioFiles();
        SequencerViewModel vm = CreateVm(files);
        SequencerTrack track = vm.Document.SelectedTrack!;
        AudioClipRegion clip = track.Clips[0];
        var (lane, w) = Show(vm);
        using (w)
        {
            // カーソル：クリップの上は移動、何もないところ・ルーラーはふつう
            w.Move(100, ClipY);
            Assert.True(lane.ShowsMoveCursor);
            w.Move(400, ClipY);
            Assert.False(lane.ShowsMoveCursor);
            w.Move(100, 10);
            Assert.False(lane.ShowsMoveCursor);

            // ドラッグで 1 拍（48px）右へ
            w.Down(100, ClipY);
            Assert.True(vm.AudioClipEditor.IsDragging);
            w.Move(148, ClipY);
            w.Up(148, ClipY);
            Assert.False(vm.AudioClipEditor.IsDragging);
            Assert.Equal(480, clip.StartTick);

            // 何もないところを押すと選択が外れる（つかまない）
            w.Down(500, ClipY);
            Assert.Null(vm.AudioClipEditor.Selected);
            w.Up(500, ClipY);
        }
    });

    [Fact]
    public void 押した場所のカーソル()
    {
        Assert.Null(AudioClipLaneControl.CursorFor(ClipPart.None));
        Assert.Same(AudioClipLaneControl.CursorFor(ClipPart.Move), AudioClipLaneControl.CursorFor(ClipPart.TrimStart));
        Assert.Same(AudioClipLaneControl.CursorFor(ClipPart.Move), AudioClipLaneControl.CursorFor(ClipPart.TrimEnd));
        Assert.Same(AudioClipLaneControl.CursorFor(ClipPart.FadeIn), AudioClipLaneControl.CursorFor(ClipPart.FadeOut));
        Assert.NotSame(AudioClipLaneControl.CursorFor(ClipPart.Gain), AudioClipLaneControl.CursorFor(ClipPart.Move));
        Assert.NotNull(AudioClipLaneControl.CursorFor(ClipPart.Gain));
    }

    [Fact]
    public void 端で縮め_上端で音量とフェード_ダブルクリックで音量を戻し_フェード付きで描ける() => Ui.Run(() =>
    {
        using var files = new TestAudioFiles();
        SequencerViewModel vm = CreateVm(files);
        AudioClipRegion clip = vm.Document.SelectedTrack!.Clips[0];
        var (lane, w) = Show(vm);
        using (w)
        {
            // 上端の帯（ルーラー 24＋余白 6＋帯 12 より上）：真ん中は音量、頭はフェードイン
            const double band = 34;
            w.Move(150, band);
            Assert.Equal(ClipPart.Gain, lane.CursorPart);
            w.Move(KeyWidth + 2, band);
            Assert.Equal(ClipPart.FadeIn, lane.CursorPart);
            w.Move(KeyWidth + 2, ClipY);
            Assert.Equal(ClipPart.Move, lane.CursorPart);

            // 右端（x=248）を 1 拍（48px）左へ → 1.5 秒
            w.Down(245, ClipY);
            w.Move(197, ClipY);
            w.Up(197, ClipY);
            Assert.Equal(1.5, clip.DurationSeconds, 3);

            // 音量の帯を 8 ピクセル上へ → +2 dB
            w.Down(150, band);
            w.Move(150, band - 8);
            w.Up(150, band - 8);
            Assert.Equal(2, clip.GainDb);

            // フェードインのつまみを右へ
            w.Down(KeyWidth + 1, band);
            w.Move(KeyWidth + 48, band);
            w.Up(KeyWidth + 48, band);
            Assert.Equal(0.5, clip.FadeInSeconds, 3);

            // フェード・音量付き、選択中（つまみの四角）で描く
            clip.FadeOutSeconds = 0.25;
            w.Render();

            // ダブルクリックで音量を 0 dB に戻す
            w.Down(150, band);
            w.Up(150, band);
            w.Down(150, band);
            w.Up(150, band);
            Assert.Equal(0, clip.GainDb);
        }
    });

    [Fact]
    public void つかみが外れたらドラッグを取り消し_ViewModelが外れていればドラッグだけ終える() => Ui.Run(() =>
    {
        using var files = new TestAudioFiles();
        SequencerViewModel vm = CreateVm(files);
        AudioClipRegion clip = vm.Document.SelectedTrack!.Clips[0];
        var (_, w) = Show(vm);
        using (w)
        {
            w.Down(100, ClipY);
            w.Move(148, ClipY);
            w.Window.Content = null;
            TestWindow.Flush();
            Assert.False(vm.AudioClipEditor.IsDragging);
            Assert.Equal(0, clip.StartTick);
        }

        var (lane2, w2) = Show(vm);
        using (w2)
        {
            w2.Down(100, ClipY);
            lane2.DataContext = null;
            w2.Move(148, ClipY);
            w2.Up(148, ClipY);
            Assert.True(vm.AudioClipEditor.IsDragging);
            vm.AudioClipEditor.CancelDrag();
        }
    });

    [Fact]
    public void ホイールで横スクロールとCtrlで拡大縮小() => Ui.Run(() =>
    {
        using var files = new TestAudioFiles();
        SequencerViewModel vm = CreateVm(files);
        PianoRollViewModel roll = vm.PianoRoll;
        var (_, w) = Show(vm);
        using (w)
        {
            // 縦ホイールで右へ、左端より前には行かない
            w.Wheel(300, ClipY, 0, -1);
            Assert.Equal(300, roll.ScrollTick, 6);
            w.Wheel(300, ClipY, 0, 10);
            Assert.Equal(0, roll.ScrollTick);

            // Ctrl＋縦で拡大・縮小、Ctrl＋横だけは何もしない
            double ppt = roll.PixelsPerTick;
            w.Wheel(300, ClipY, 0, 1, RawInputModifiers.Control);
            Assert.True(roll.PixelsPerTick > ppt);
            w.Wheel(10, ClipY, 0, -1, RawInputModifiers.Control);
            Assert.Equal(ppt, roll.PixelsPerTick, 6);
            w.Wheel(300, ClipY, 1, 0, RawInputModifiers.Control);
            Assert.Equal(ppt, roll.PixelsPerTick, 6);
        }

        // Mac は ⌘ で拡大し、Ctrl では拡大しない（横スクロールになる）
        var (_, mac) = Show(vm, OsKind.MacOS);
        using (mac)
        {
            double ppt = roll.PixelsPerTick;
            mac.Wheel(300, ClipY, 0, 1, RawInputModifiers.Meta);
            Assert.True(roll.PixelsPerTick > ppt);
            ppt = roll.PixelsPerTick;
            mac.Wheel(300, ClipY, 0, -1, RawInputModifiers.Control);
            Assert.Equal(ppt, roll.PixelsPerTick, 6);
        }
    });

    [Fact]
    public void クリップを右クリックすると曲のテンポに合わせるメニューを出す() => Ui.Run(() =>
    {
        using var files = new TestAudioFiles();
        SequencerViewModel vm = CreateVm(files);
        AudioClipRegion clip = vm.Document.SelectedTrack!.Clips[0];
        clip.SourceTempo = 120;
        clip.FollowTempo = true;
        var (lane, w) = Show(vm);
        using (w)
        {
            w.Render(); // 合わせるクリップは名前に印を付けて描く

            // 左の欄・ルーラー・クリップの外では出さない
            w.Down(10, ClipY, MouseButton.Right);
            w.Up(10, ClipY, MouseButton.Right);
            w.Down(100, 10, MouseButton.Right);
            w.Up(100, 10, MouseButton.Right);
            w.Down(500, ClipY, MouseButton.Right);
            w.Up(500, ClipY, MouseButton.Right);
            Assert.Null(lane.LastContextMenu);

            w.Down(100, ClipY, MouseButton.Right);
            w.Up(100, ClipY, MouseButton.Right);
            ContextMenu menu = Assert.IsType<ContextMenu>(lane.LastContextMenu);
            var items = Assert.IsAssignableFrom<IReadOnlyList<Control>>(menu.ItemsSource);
            Assert.Equal(ClipMenu.CheckMark + "曲のテンポに合わせる", Assert.IsType<MenuItem>(items[0]).Header);
            Assert.Same(clip, vm.AudioClipEditor.Selected);
            menu.Close();

            // ドラッグ中（クリップ・ルーラー）は出さない
            w.Down(100, ClipY);
            Assert.False(lane.OpenClipMenu(vm, new Point(100, ClipY)));
            w.Up(100, ClipY);
            w.Down(100, 10);
            Assert.False(lane.OpenClipMenu(vm, new Point(100, ClipY)));
            w.Up(100, 10);
        }

        // ViewModel がなければ右クリックしても何もしない
        var (empty, w2) = Show(null);
        using (w2)
        {
            w2.Down(100, ClipY, MouseButton.Right);
            w2.Up(100, ClipY, MouseButton.Right);
            Assert.Null(empty.LastContextMenu);
        }
    });
}
