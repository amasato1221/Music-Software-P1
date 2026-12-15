using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Avalonia;
using MusicSoftware.Player.Download;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Avalonia.Tests;

/// <summary>取り込み・パート分離・トラック変換の窓。</summary>
public sealed class WindowTests
{
    /// <summary>画面の処理を回しながら、条件を満たすまで待つ（遅い CI でも通るよう最大 30 秒）。</summary>
    private static void WaitUntil(Func<bool> condition)
    {
        DateTime limit = DateTime.UtcNow.AddSeconds(30);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < limit, "待ちきれませんでした");
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
    }

    [Fact]
    public void 取り込みの窓_処理中は入力欄を止め_終わったら戻す_他の変化では変えない() => Ui.Run(() =>
    {
        var f = new YouTubeFixture();
        f.Runner.DownloadWaitsForCancel = true;
        using var vm = new YouTubeImportViewModel(f.Context, f.Deps, _ => { });
        vm.Url = YouTubeFixture.VideoUrl;
        var window = new YouTubeImportWindow(vm);
        window.Show();
        TestWindow.Flush();
        Assert.True(window.IsIdle);
        Assert.True(window.UrlBox.IsEnabled);
        Assert.Equal(vm.Url.Length, window.UrlBox.SelectionEnd - window.UrlBox.SelectionStart);   // 開いたら全選択

        vm.DownloadCommand.Execute(null);
        WaitUntil(() => vm.IsBusy);
        Assert.False(window.IsIdle);
        Assert.False(window.UrlBox.IsEnabled);
        Assert.False(window.FormatBox.IsEnabled);

        vm.CancelCommand.Execute(null);
        WaitUntil(() => !vm.IsBusy);
        Assert.True(window.UrlBox.IsEnabled);
        Assert.True(window.FormatBox.IsEnabled);

        // 閉じたあとは ViewModel の変化を追わない
        window.Close();
        vm.DownloadCommand.Execute(null);
        WaitUntil(() => vm.IsBusy);
        Assert.True(window.UrlBox.IsEnabled);
        vm.CancelCommand.Execute(null);
        WaitUntil(() => !vm.IsBusy);
    });

    [Fact]
    public void 取り込みの窓_XAMLの読み込み用と引数の確認() => Ui.Run(() =>
    {
        var empty = new YouTubeImportWindow();
        Assert.True(empty.IsIdle);
        Assert.Throws<ArgumentNullException>(() => new YouTubeImportWindow(null!));
    });

    private static readonly string StemFolder = Path.Combine(SeparationFixture.SaveFolder, "曲名");

    /// <summary>分離済みのパート（ドラム・ベース）を開ける状態の道具。</summary>
    private static SeparationFixture WithStems()
    {
        var f = new SeparationFixture();
        var services = new TranscriptionServices { OpenNoteModel = () => new FakeNoteModel() };
        f.TrackConversion = (StemTrackConverterRegistry.CreateDefault(services), services);
        foreach (StemKind kind in new[] { StemKind.Drums, StemKind.Bass })
        {
            f.Files[Path.Combine(StemFolder, StemKinds.FileName(kind))] = SeparationFixture.MakeWav(new float[200]);
        }

        f.Dialogs.FolderResult = StemFolder;
        return f;
    }

    [Fact]
    public void パート分離の窓_選んだ曲にするボタン_パートの表示が切り替わる() => Ui.Run(() =>
    {
        SeparationFixture f = WithStems();
        f.AddSong(SeparationFixture.Song, 300);
        using StemSeparationViewModel vm = f.CreateViewModel();
        var window = new StemSeparationWindow(vm, () => SeparationFixture.Song);
        window.Show();
        TestWindow.Flush();

        window.UseSelectedButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(SeparationFixture.Song, vm.SourcePath);

        Assert.True(window.NoStemsHint.IsVisible);
        Assert.False(window.StemsPanel.IsVisible);
        vm.OpenResultCommand.Execute(null);
        TestWindow.Flush();
        Assert.False(window.NoStemsHint.IsVisible);
        Assert.True(window.StemsPanel.IsVisible);
        Assert.True(window.ConvertButton.IsEnabled);
        window.Close();
    });

    [Fact]
    public void パート分離の窓_ボーカルの扱いを選べ_分離中は選べない() => Ui.Run(() =>
    {
        var f = new SeparationFixture();
        f.InstallModel();
        f.AddSong(SeparationFixture.Song, 300);
        using StemSeparationViewModel vm = f.CreateViewModel();
        var window = new StemSeparationWindow(vm, () => null);
        var duringRun = new List<bool>();
        f.ModelFactory = _ => new FakeStemModel { OnRun = _ => duringRun.Add(window.VocalModeBox.IsEnabled) };
        window.Show();
        TestWindow.Flush();

        Assert.Equal(3, window.VocalModeBox.ItemCount);
        Assert.Equal(StemVocalMode.Auto, ((VocalModeOption)window.VocalModeBox.SelectedItem!).Mode);
        Assert.True(window.VocalModeBox.IsEnabled);

        window.VocalModeBox.SelectedIndex = 2;   // なし（インスト曲）
        TestWindow.Flush();
        Assert.Equal(StemVocalMode.Absent, vm.SelectedVocalMode.Mode);

        vm.SetSource(SeparationFixture.Song);
        vm.SeparateCommand.Execute(null);
        WaitUntil(() => !vm.IsBusy && duringRun.Count > 0);
        TestWindow.Flush();

        Assert.All(duringRun, Assert.False);
        Assert.True(window.VocalModeBox.IsEnabled);
        Assert.Equal(3, vm.Stems.Count);
        window.Close();
    });

    [Fact]
    public void パート分離の窓_細かさを選ぶと6パートに分かれ_分離中は選べない() => Ui.Run(() =>
    {
        var f = new SeparationFixture();
        f.InstallSixModel();
        f.AddSong(SeparationFixture.Song, 300);
        using StemSeparationViewModel vm = f.CreateViewModel();
        var window = new StemSeparationWindow(vm, () => null);
        var duringRun = new List<bool>();
        f.ModelFactory = _ => new FakeStemModel(stemCount: 6) { OnRun = _ => duringRun.Add(window.LayoutBox.IsEnabled) };
        window.Show();
        TestWindow.Flush();

        Assert.Equal(2, window.LayoutBox.ItemCount);
        Assert.Equal(StemLayout.Four, ((StemLayoutOption)window.LayoutBox.SelectedItem!).Layout);
        Assert.True(window.LayoutBox.IsEnabled);

        window.LayoutBox.SelectedIndex = 1;   // 6パート
        window.VocalModeBox.SelectedIndex = 1;   // あり
        TestWindow.Flush();
        Assert.Equal(StemLayout.Six, vm.SelectedLayout.Layout);

        vm.SetSource(SeparationFixture.Song);
        vm.SeparateCommand.Execute(null);
        WaitUntil(() => !vm.IsBusy && duringRun.Count > 0);
        TestWindow.Flush();

        Assert.All(duringRun, Assert.False);
        Assert.True(window.LayoutBox.IsEnabled);
        Assert.Equal(6, vm.Stems.Count);
        window.Close();
    });

    [Fact]
    public void パート分離の窓_計算のしかたを選べ_分離中は選べない() => Ui.Run(() =>
    {
        var f = new SeparationFixture();
        f.InstallModel();
        f.AddSong(SeparationFixture.Song, 300);
        using StemSeparationViewModel vm = f.CreateViewModel(windowOpen: false);
        var window = new StemSeparationWindow(vm, () => null);
        Assert.True(vm.IsWindowOpen);   // 窓を作ると開いている扱い
        var duringRun = new List<bool>();
        f.ModelFactory = _ => new FakeStemModel
        {
            OnRun = _ =>
            {
                duringRun.Add(window.DeviceBox.IsEnabled);
                duringRun.Add(window.ThreadModeBox.IsEnabled);
            },
        };
        window.Show();
        TestWindow.Flush();

        Assert.Equal(2, window.DeviceBox.ItemCount);
        Assert.Equal(2, window.ThreadModeBox.ItemCount);
        Assert.Equal(AiDevice.Auto, ((AiDeviceOption)window.DeviceBox.SelectedItem!).Device);
        Assert.Equal(AiThreadMode.Fast, ((AiThreadModeOption)window.ThreadModeBox.SelectedItem!).Mode);

        window.DeviceBox.SelectedIndex = 1;       // CPU だけ
        window.ThreadModeBox.SelectedIndex = 1;   // ほかの作業優先
        TestWindow.Flush();
        Assert.Equal(new OnnxComputeOptions(AiDevice.CpuOnly, AiThreadMode.Background), vm.ComputeOptions);

        vm.SetSource(SeparationFixture.Song);
        vm.SeparateCommand.Execute(null);
        WaitUntil(() => !vm.IsBusy && duringRun.Count > 0);
        TestWindow.Flush();

        Assert.All(duringRun, Assert.False);
        Assert.True(window.DeviceBox.IsEnabled);
        Assert.True(window.ThreadModeBox.IsEnabled);
        Assert.Equal(new[] { new OnnxComputeOptions(AiDevice.CpuOnly, AiThreadMode.Background) }, f.OpenedModelCompute);
        Assert.Equal(0, f.Dialogs.ConfirmCount);   // 窓が開いているので完了の確認は出さない

        window.Close();
        TestWindow.Flush();
        Assert.False(vm.IsWindowOpen);
    });

    [Fact]
    public void パート分離の窓_分離中は曲の切り替えを止め_終わったら戻す() => Ui.Run(() =>
    {
        var f = new SeparationFixture();
        f.InstallModel();
        f.AddSong(SeparationFixture.Song, 300);
        using StemSeparationViewModel vm = f.CreateViewModel();
        var window = new StemSeparationWindow(vm, () => null);
        var duringRun = new List<bool>();
        f.ModelFactory = _ => new FakeStemModel { OnRun = _ => duringRun.Add(window.UseSelectedButton.IsEnabled) };
        window.Show();
        vm.SetSource(SeparationFixture.Song);

        vm.SeparateCommand.Execute(null);
        WaitUntil(() => !vm.IsBusy && duringRun.Count > 0);

        Assert.All(duringRun, Assert.False);
        Assert.True(window.IsIdle);
        Assert.True(window.UseSelectedButton.IsEnabled);

        // 閉じたあとは追わない（例外にならない）
        window.Close();
        vm.SetSource(null);
    });

    [Fact]
    public void パート分離の窓_トラックに変換の窓を開いて閉じたら片付ける_変換できなければ開かない() => Ui.Run(() =>
    {
        SeparationFixture f = WithStems();
        using StemSeparationViewModel vm = f.CreateViewModel();
        var window = new StemSeparationWindow(vm, () => null);
        window.Show();
        TestWindow.Flush();

        // パートがない → 開かない
        Task none = window.ConvertToTracksAsync();
        Assert.True(none.IsCompleted);
        Assert.Null(window.ConversionWindow);

        vm.OpenResultCommand.Execute(null);
        TestWindow.Flush();
        window.ConvertButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        TestWindow.Flush();
        StemToTracksWindow dialog = window.ConversionWindow!;
        Assert.NotNull(dialog);
        Assert.Same(window, dialog.Owner);

        dialog.Close();
        WaitUntil(() => window.ConversionWindow is null);
        window.Close();
    });

    [Fact]
    public void パート分離の窓_XAMLの読み込み用と引数の確認() => Ui.Run(() =>
    {
        var empty = new StemSeparationWindow();
        Assert.True(empty.IsIdle);
        empty.UseSelectedTrack();   // ViewModel がなければ何もしない
        Assert.True(empty.ConvertToTracksAsync().IsCompleted);

        using StemSeparationViewModel vm = new SeparationFixture().CreateViewModel();
        Assert.Throws<ArgumentNullException>(() => new StemSeparationWindow(null!, () => null));
        Assert.Throws<ArgumentNullException>(() => new StemSeparationWindow(vm, null!));
    });

    [Fact]
    public void 変換の窓_開くとテンポを推定_閉じるボタンと送り終わりで閉じ_閉じるときは中止する() => Ui.Run(() =>
    {
        var f = new ConversionFixture();
        using StemToTracksViewModel vm = f.Create();
        var window = new StemToTracksWindow(vm);
        window.Show();
        TestWindow.Flush();
        Assert.Equal(2, window.RowList.ItemCount);
        var closed = false;
        window.Closed += (_, _) => closed = true;

        window.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.True(closed);

        // シーケンサーへ送り終わったら閉じる
        using StemToTracksViewModel vm2 = f.Create();
        var window2 = new StemToTracksWindow(vm2);
        bool closed2 = false;
        window2.Closed += (_, _) => closed2 = true;
        window2.Show();
        vm2.SendCommand.Execute(null);
        WaitUntil(() => closed2);
        Assert.Contains(ModeIdsSequencer, f.Navigator.Switched);

        Assert.Throws<ArgumentNullException>(() => new StemToTracksWindow(null!));
        Assert.NotNull(new StemToTracksWindow().CloseButton);
    });

    private const string ModeIdsSequencer = MusicSoftware.Core.Modes.ModeIds.Sequencer;
}
