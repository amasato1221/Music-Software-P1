using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Threading;
using Microsoft.Diagnostics.Runtime;
using MusicSoftware.App.Services;
using MusicSoftware.App.Views;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Audio.Synthesis;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Platform.Windows;
using MusicSoftware.Shared.Wpf.Modes;
using MusicSoftware.Shared.Wpf.Services;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.App.PreviewTests;

/// <summary>
/// 本物のメイン画面を作り、7つのモードとシーケンサーのミキサーを描いて PNG に保存する（見た目の確認用）。
/// 同じ PNG を Windows 版の説明書（PDF）の画面写真にも使う。部品の位置を同じ名前の .json に書く（docs/02_詳細設計書.md 2.21）。
/// 部品の作り方は App.OnStartup と同じ。音声・MIDI の機器は開かない。
/// </summary>
public class ScreenPreviewTests
{
    private static readonly string OutputDir = FindOutputDir();

    /// <summary>描画の待ち時間の上限。超えたら（確認ダイアログなどで止まったら）失敗にする。</summary>
    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromMinutes(5);

    /// <summary>今どこまで進んだか（止まったときに失敗のメッセージに出す）。</summary>
    private static volatile string _step = "開始前";

    [Fact]
    public void 全モードの画面を画像にする()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                Capture();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        int managedId = thread.ManagedThreadId;
        if (!thread.Join(CaptureTimeout))
        {
            // CI では画面を操作できないため、止まったまま待ち続けないようにする。原因が分かるよう描画スレッドの呼び出し履歴も出す
            throw new TimeoutException($"画面の描画が {CaptureTimeout.TotalMinutes} 分で終わりませんでした。止まった所: {_step}\n{DescribeStack(managedId)}");
        }

        if (error is not null)
        {
            throw new InvalidOperationException("画面の描画で例外が出ました。", error);
        }
    }

    /// <summary>
    /// App.xaml の Application.Resources と同じものを作る（App.xaml を変えたらここも合わせる）。
    /// </summary>
    private static ResourceDictionary CreateAppResources()
    {
        var resources = new ResourceDictionary();
        resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/MusicSoftware.Shared.Wpf;component/Theme/DarkTheme.xaml", UriKind.Absolute),
        });
        resources.Add("BoolToVisibility", new System.Windows.Controls.BooleanToVisibilityConverter());

        var window = new Style(typeof(Window));
        window.Setters.Add(new Setter(Control.FontFamilyProperty, new FontFamily("Yu Gothic UI, Meiryo UI, Segoe UI")));
        window.Setters.Add(new Setter(Control.FontSizeProperty, 13.0));
        resources.Add(typeof(Window), window);

        var button = new Style(typeof(System.Windows.Controls.Button), (Style)resources["Theme.Button"]);
        button.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(4, 0, 4, 0)));
        button.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 3, 10, 3)));
        button.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 72.0));
        resources.Add(typeof(System.Windows.Controls.Button), button);
        return resources;
    }

    /// <summary>止まったスレッドの呼び出し履歴を文字にする（自分のプロセスのスナップショットを ClrMD で読む）。</summary>
    private static string DescribeStack(int managedThreadId)
    {
        try
        {
            using DataTarget target = DataTarget.CreateSnapshotAndAttach(Environment.ProcessId);
            using ClrRuntime runtime = target.ClrVersions[0].CreateRuntime();
            ClrThread? stuck = runtime.Threads.FirstOrDefault(t => t.ManagedThreadId == managedThreadId);
            if (stuck is null)
            {
                return "（呼び出し履歴: スレッドが見つかりません）";
            }

            IEnumerable<string> frames = stuck.EnumerateStackTrace().Take(80).Select(f => "  " + (f.Method?.Signature ?? f.FrameName ?? f.Kind.ToString()));
            return "呼び出し履歴:\n" + string.Join("\n", frames);
        }
        catch (Exception ex)
        {
            return $"（呼び出し履歴を取れませんでした: {ex.GetType().Name} {ex.Message}）";
        }
    }

    /// <summary>
    /// "/Assets/app.ico" などの相対パックURIを、アプリ本体（MusicSoftware.App）から探すようにする。
    /// </summary>
    /// <remarks>
    /// WPF は相対パックURIを入口のアセンブリから探すが、テスト実行時の入口はテストホストなので
    /// app.ico が見つからない。Application.ResourceAssembly の setter は入口のアセンブリがあると
    /// 例外になるため、WPF 内部の保存先（Application と BaseUriHelper）をリフレクションで書き換える。
    /// テスト専用の処理で、アプリ本体の動作には関係しない。
    /// </remarks>
    private static void UseAppAsResourceAssembly()
    {
        Assembly appAssembly = typeof(App).Assembly;
        FieldInfo appField = typeof(Application).GetField("_resourceAssembly", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("Application._resourceAssembly が見つかりません。");
        appField.SetValue(null, appAssembly);
        PropertyInfo uriProperty = typeof(BaseUriHelper).GetProperty("ResourceAssembly", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("BaseUriHelper.ResourceAssembly が見つかりません。");
        uriProperty.SetValue(null, appAssembly);
    }

    private static void Capture()
    {
        _step = "App の作成";
        UseAppAsResourceAssembly();
        // App（本物）は作らない。Application のコンストラクターが OnStartup の呼び出しを予約するため、
        // 画面の処理を進めた時点で本物の起動処理（更新の確認・2つ目のメイン画面など）が走り、
        // テスト環境では Velopack の例外 → App のエラー表示（MessageBox）で止まってしまう。
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources = CreateAppResources();
        WindowTheme.Install();

        string dataDir = Path.Combine(Path.GetTempPath(), "music-software-preview", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        IAppLogger logger = new NullLogger();
        var settings = new JsonSettingsStore(Path.Combine(dataDir, "settings.json"), logger);
        var dispatcher = new WpfUiDispatcher(Dispatcher.CurrentDispatcher);
        var bridge = new ShellBridge();
        PlatformServices platform = WindowsPlatform.Create(logger);
        IAudioOutputDevice output = platform.AudioOutput;
        IAudioInputDevice input = platform.AudioInput;
        IMidiInputDevice midi = platform.MidiInput;
        var playlistSink = new PlaylistSinkProxy(bridge);
        var synthFactory = new SynthesizerFactoryProxy();
        MainWindow? window = null;
        var context = new ModeContext
        {
            Dispatcher = dispatcher,
            Dialogs = new NoUiDialogService(),
            Settings = settings,
            Logger = logger,
            Status = bridge,
            Navigator = bridge,
            AudioOutput = output,
            AudioInput = input,
            MidiInput = new FilteringMidiInput(midi),
            SynthesizerFactory = synthFactory,
            PlaylistSink = playlistSink,
        };

        _step = "モードの作成";
        IReadOnlyList<IModeViewFactory> factories = ModeCatalog.CreateAll(context, logger);
        foreach (IModeModule module in factories.Select(f => f.Module))
        {
            if (module is IPlaylistSink sink)
            {
                playlistSink.Target = sink;
            }

            if (module is MusicSoftware.Audio.Abstractions.ISynthesizerFactory factory && synthFactory.Target is null)
            {
                synthFactory.Target = factory;
            }
        }

        var shell = new ShellViewModel(factories.Select(f => f.Module), settings, new UpdateCoordinator(new NoUpdateClient()), dispatcher, logger, "0.7.0")
        {
            OutputDeviceName = "スピーカー（プレビュー）",
        };
        bridge.Shell = shell;
        _step = "ShellViewModel.Initialize";
        shell.Initialize();
        // スマホから取り込み（受け付けは始めない）
        var phoneImport = MusicSoftware.App.PhoneImport.PhoneImportComponents.Create(
            () => shell.AppSettings, () => { }, factories.Select(f => f.Module), playlistSink, dispatcher, bridge, platform.WavConverter, logger);
        _step = "MainWindow の作成";
        window = new MainWindow(shell, factories, new AppServices(output, input, midi, logger, phoneImport))
        {
            Width = 1400,
            Height = 880,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = 0,
            Top = 0,
        };
        _step = "MainWindow.Show";
        window.Show();
        Pump();

        _step = "シーケンサーの準備";
        PrepareSequencer(factories);
        for (int i = 0; i < shell.Modes.Count; i++)
        {
            // パネル（素材ブラウザ）は左に常に出ているので、モード画面の画像に一緒に写る
            if (shell.IsPanel(shell.Modes[i].Id))
            {
                continue;
            }

            _step = $"モード {i + 1}（{shell.Modes[i].DisplayName}）の表示";
            shell.SelectedIndex = i;
            Pump();
            Save(window, $"{i + 1:00}_{Safe(shell.Modes[i].DisplayName)}.png");
        }

        // シーケンサーのミキサー
        int seq = shell.Modes.ToList().FindIndex(m => m.Id == ModeIds.Sequencer);
        if (seq >= 0 && shell.Modes[seq].ViewModel is SequencerViewModel vm)
        {
            _step = "ミキサーの表示";
            shell.SelectedIndex = seq;
            vm.IsMixerView = true;
            Pump();
            Save(window, "08_シーケンサー_ミキサー.png");
            _step = "ステップ入力の表示";
            vm.IsStepView = true;
            Pump();
            Save(window, "09_シーケンサー_ステップ入力.png");
        }

        // 表示の大きさ 150%（Issue #125）：切替パネル（SectionPager）が画面からはみ出さず、ページの切り替えに落ちることを確かめる
        _step = "表示の大きさ 150% の確認";
        if (shell.Modes[seq].ViewModel is SequencerViewModel pianoRoll)
        {
            pianoRoll.IsPianoRollView = true;
        }

        window.ApplyUiScale(150);
        for (int i = 0; i < shell.Modes.Count; i++)
        {
            if (shell.IsPanel(shell.Modes[i].Id))
            {
                continue;
            }

            _step = $"表示の大きさ 150%：モード {i + 1}（{shell.Modes[i].DisplayName}）";
            shell.SelectedIndex = i;
            Pump();
            AssertPagersFit(window, _step);
            Save(window, $"15_表示150%_{i + 1:00}_{Safe(shell.Modes[i].DisplayName)}.png");
        }

        window.ApplyUiScale(100);
        Pump();

        // 意見・要望を送る画面（送り先は何もしない仮のもの。添える画面の画像も実際に作る）
        _step = "意見・要望を送る画面の表示";
        byte[]? snapshot = WindowSnapshot.ToPng(window);
        Assert.NotNull(snapshot);
        var feedbackVm = new FeedbackViewModel(
            new PreviewFeedbackSender(),
            new MusicSoftware.Core.Feedback.FeedbackSession(),
            new MusicSoftware.Core.Diagnostics.PrivacyScrubber(null, null),
            () => null,
            snapshot)
        {
            Message = "録音したあとに再生ボタンが押せなくなることがあります。",
            IncludeScreenshot = true,
        };
        var feedback = new FeedbackWindow(feedbackVm) { ShowActivated = false, Owner = window };
        feedback.Show();
        Pump();
        Save(feedback, "10_意見・要望を送る.png");
        feedback.Close();
        Pump();

        // ようこそ画面と使い方の手引き（アプリに埋め込んだ docs/使い方/ を読む。シーケンサーのページから開く）
        _step = "ようこそ画面の表示";
        var welcome = new WelcomeWindow(shell) { ShowActivated = false, Owner = window };
        welcome.Show();
        Pump();
        Save(welcome, "11_ようこそ.png");
        welcome.Close();
        Pump();

        _step = "使い方の表示";
        shell.LoadUserGuide(MusicSoftware.Core.Help.UserGuideResources.Read(typeof(MainWindow).Assembly, logger));
        Assert.Equal(8, shell.UserGuide.Count);
        shell.SelectedIndex = seq;
        var guide = new UserGuideWindow(shell.UserGuide, shell.UserGuideStartIndex) { ShowActivated = false, Owner = window };
        guide.Show();
        Pump();
        Save(guide, "12_使い方.png");
        guide.Close();
        Pump();

        // 設定の画面（説明書に載せる。デバイスは偽物の一覧）
        _step = "設定の表示";
        var settingsVm = new SettingsViewModel(shell.AppSettings, new[] { new DeviceChoice(null, "既定のデバイス") }, Array.Empty<string>());
        var settingsWindow = new SettingsWindow(settingsVm) { ShowActivated = false, Owner = window };
        settingsWindow.Show();
        Pump();
        Save(settingsWindow, "15_設定.png");
        settingsWindow.Close();
        Pump();

        // 機能ツアー（コーチマーク）：最後まで進め、どの場所も部品を囲めることを確かめる。最初とシーケンサーの場所を画像にする
        _step = "機能ツアーの表示";
        if (shell.Modes[seq].ViewModel is SequencerViewModel seqVm)
        {
            // ステップ入力・ミキサーの表示のままだとピアノロールが隠れて囲めない（その場合は吹き出しを中央に出す）
            seqVm.IsPianoRollView = true;
        }

        Task tour = window.RunTourAsync();
        var steps = MusicSoftware.Core.Help.FeatureTour.Steps;
        for (int i = 0; i < steps.Count; i++)
        {
            _step = $"機能ツアー {i + 1}（{steps[i].TargetId}）";
            Pump();
            Assert.True(window.TourOverlay.Visibility == Visibility.Visible, _step);
            Assert.Equal(steps[i].Title, window.TourOverlay.TitleText.Text);
            Assert.True(window.TourOverlay.Highlight is not null, $"{steps[i].TargetId} が見つからない");
            if (i == 0)
            {
                Save(window, "13_機能ツアー_はじめ.png");
            }
            else if (steps[i].TargetId == MusicSoftware.Core.Help.TourTargets.SequencerPianoRoll)
            {
                Save(window, "14_機能ツアー_シーケンサー.png");
            }

            window.TourOverlay.NextButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }

        Pump();
        Assert.True(tour.IsCompleted);
        Assert.Null(window.Tour);

        _step = "終了処理";
        window.Close();
        Pump();

        // 終了時に画面の配置（素材ブラウザのパネルを含む）が保存されている（詳細設計書 2.13）
        _step = "配置の保存の確認";
        var savedApp = settings.Load<AppSettings>(ModeIds.App);
        Assert.NotNull(savedApp.DockLayout);
        Assert.Contains("browser", savedApp.DockLayout, StringComparison.Ordinal);
        Assert.Equal(MusicSoftware.Core.Layout.DockLayoutPlan.CurrentVersion, savedApp.DockLayoutVersion);
        phoneImport.Dispose();
        app.Shutdown();
        _step = "完了";
    }

    // シーケンサーにトラックとノートを入れて、トラックの色が分かるようにする
    private static void PrepareSequencer(IReadOnlyList<IModeViewFactory> factories)
    {
        if (factories.Select(f => f.Module.ViewModel).OfType<SequencerViewModel>().FirstOrDefault() is not { } vm)
        {
            return;
        }

        string[] names = { "ドラム", "ベース", "ピアノ", "ストリングス", "リード", "パッド" };
        while (vm.Tracks.Count < names.Length && vm.AddTrackCommand.CanExecute(null))
        {
            vm.AddTrackCommand.Execute(null);
        }

        var random = new Random(1);
        for (int t = 0; t < vm.Tracks.Count; t++)
        {
            SequencerTrack track = vm.Tracks[t].Model;
            if (t < names.Length)
            {
                track.Name = names[t];
            }

            int baseNote = 48 + (t * 5);
            for (int k = 0; k < 24; k++)
            {
                int note = baseNote + random.Next(0, 12);
                track.Notes.Add(new NoteEvent(k * 240L, 220, note, 50 + random.Next(0, 78)));
            }
        }

        vm.SelectedTrack = vm.Tracks[Math.Min(2, vm.Tracks.Count - 1)];
    }

    /// <summary>
    /// 画面の処理を進める。暇になったら（ContextIdle）、または 300ms たったら抜ける。
    /// </summary>
    /// <remarks>
    /// メーターや時計のタイマーが動き続けると ContextIdle まで下がらないことがあるため、時間でも抜ける。
    /// </remarks>
    private static void Pump()
    {
        for (int i = 0; i < 10; i++)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(300) };
            timer.Tick += (_, _) => frame.Continue = false;
            timer.Start();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
            timer.Stop();
            Thread.Sleep(30);
        }
    }

    private static void Save(Window window, string fileName)
    {
        window.UpdateLayout();
        var visual = (FrameworkElement)window.Content;
        double w = visual.ActualWidth;
        double h = visual.ActualHeight;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(w), (int)Math.Ceiling(h), 96, 96, PixelFormats.Pbgra32);
        var drawing = new DrawingVisual();
        using (DrawingContext dc = drawing.RenderOpen())
        {
            dc.DrawRectangle(window.Background ?? ThemeBrushes.Background, null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(visual), null, new Rect(0, 0, w, h));
        }

        bitmap.Render(drawing);
        Directory.CreateDirectory(OutputDir);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (FileStream stream = File.Create(Path.Combine(OutputDir, fileName)))
        {
            encoder.Save(stream);
        }

        SaveTargets(visual, Path.Combine(OutputDir, Path.ChangeExtension(fileName, ".json")), bitmap.PixelWidth, bitmap.PixelHeight);
    }

    /// <summary>
    /// 機能ツアーの目印（CoachMark.Id）の付いた部品の位置を json に書く（説明書の PDF で番号の枠を描くため。docs/02_詳細設計書.md 2.21）。
    /// 位置は写真（窓の中身）の左上からの px。写っていない目印は書かない。
    /// </summary>
    private static void SaveTargets(FrameworkElement root, string path, int width, int height)
    {
        var targets = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (string id in typeof(MusicSoftware.Core.Help.TourTargets).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue()!))
        {
            if (MusicSoftware.Shared.Wpf.Controls.CoachMark.Find(root, id) is { } element && element.IsDescendantOf(root))
            {
                Point p = element.TransformToAncestor(root).Transform(new Point(0, 0));
                targets[id] = new { x = Math.Round(p.X, 1), y = Math.Round(p.Y, 1), width = Math.Round(element.ActualWidth, 1), height = Math.Round(element.ActualHeight, 1) };
            }
        }

        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new { width, height, targets }));
    }

    /// <summary>
    /// 見えている切替パネルが、どれもウィンドウの横幅に収まっていることを確かめる（拡大しても横にはみ出さない）。
    /// </summary>
    private static void AssertPagersFit(Window window, string step)
    {
        var root = (FrameworkElement)window.Content;
        double limit = root.ActualWidth + 1;
        int checkedCount = 0;
        foreach (MusicSoftware.Shared.Wpf.Controls.SectionPager pager in Descendants(root).OfType<MusicSoftware.Shared.Wpf.Controls.SectionPager>())
        {
            if (!pager.IsVisible || pager.ActualWidth < 1)
            {
                continue;
            }

            Rect bounds = pager.TransformToAncestor(root).TransformBounds(new Rect(0, 0, pager.ActualWidth, pager.ActualHeight));
            Assert.True(bounds.Right <= limit, $"{step}: 切替パネルが横にはみ出しています（右端 {bounds.Right:0} > 幅 {limit:0}）");
            checkedCount++;
        }

        Console.WriteLine($"{step}: 切替パネル {checkedCount} 個を確認");
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (DependencyObject grandChild in Descendants(child))
            {
                yield return grandChild;
            }
        }
    }

    private static string Safe(string name)
        => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

    private static string FindOutputDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "MusicSoftware.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir?.FullName ?? Path.GetTempPath(), "TestResults", "theme-previews");
    }

    /// <summary>
    /// ダイアログを出さない（プレビュー用）。
    /// </summary>
    /// <remarks>
    /// CI では誰もダイアログを閉じられないため、本物の WpfDialogService を使うと、
    /// 例えば終了時の「変更を破棄しますか」で止まったままになる。確認は「はい」（破棄して閉じる）とし、
    /// エラーは出力に書くだけにする。
    /// </remarks>
    private sealed class NoUiDialogService : IDialogService
    {
        public IReadOnlyList<string> OpenFiles(string title, string filter, bool multiselect) => Array.Empty<string>();

        public string? SaveFile(string title, string filter, string defaultFileName) => null;

        public string? PickFolder(string title) => null;

        public bool Confirm(string title, string message) => true;

        public void ShowError(string title, string message) => Console.WriteLine($"[{title}] {message}");
    }

    /// <summary>更新を確認しない（プレビュー用）。</summary>
    private sealed class NoUpdateClient : IUpdateClient
    {
        public bool IsInstalled => false;

        public string? CurrentVersion => null;

        public Task<UpdateCheckResult?> CheckForUpdateAsync(CancellationToken cancellationToken) => Task.FromResult<UpdateCheckResult?>(null);

        public Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken) => Task.CompletedTask;

        public void ApplyAndRestart()
        {
        }

        public void ApplyOnExit()
        {
        }
    }

    /// <summary>何も送らない意見の送り先（画面のプレビュー用）。</summary>
    private sealed class PreviewFeedbackSender : MusicSoftware.Core.Feedback.IFeedbackSender
    {
        public Task<bool> SendAsync(MusicSoftware.Core.Feedback.FeedbackRequest request) => Task.FromResult(true);
    }
}
