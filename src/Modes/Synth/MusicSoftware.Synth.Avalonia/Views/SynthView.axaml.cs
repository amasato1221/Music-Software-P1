using Avalonia.Controls;
using Avalonia.Threading;
using MusicSoftware.Shared.Avalonia.Controls;
using MusicSoftware.Synth.ViewModels;

namespace MusicSoftware.Synth.Avalonia.Views;

/// <summary>シンセサイザーの画面（Avalonia 版）。</summary>
public partial class SynthView : UserControl
{
    /// <summary>オシロスコープの更新間隔（約30回／秒）</summary>
    internal static readonly TimeSpan ScopeInterval = TimeSpan.FromMilliseconds(33);

    private readonly SynthViewModel _viewModel;
    private readonly DispatcherTimer _scopeTimer;

    /// <summary>画面の設計（プレビュー）用。実際には使わない。</summary>
    public SynthView()
    {
        InitializeComponent();
        _viewModel = null!;
        _scopeTimer = new DispatcherTimer();
    }

    /// <summary>作成する。</summary>
    public SynthView(SynthViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;

        // プリセット名の入力画面（D-03）
        viewModel.PresetNamePrompt = defaultName => PresetNameWindow.Ask(TopLevel.GetTopLevel(this) as Window, defaultName);

        PianoKeys.NotePressed += OnNotePressed;
        PianoKeys.NoteReleased += OnNoteReleased;

        // オシロスコープは約30回／秒で更新する（表示中だけ）
        _scopeTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = ScopeInterval };
        _scopeTimer.Tick += OnScopeTick;
        AttachedToVisualTree += (_, _) => _scopeTimer.Start();
        DetachedFromVisualTree += (_, _) => _scopeTimer.Stop();
    }

    /// <summary>オシロスコープの更新が動いているか（テスト用）。</summary>
    internal bool IsScopeRunning => _scopeTimer.IsEnabled;

    /// <summary>オシロスコープを1回更新する（テスト用。タイマーの1回分と同じ）。</summary>
    internal void TickScope() => OnScopeTick(this, EventArgs.Empty);

    /// <summary>「送る ▾」のメニューを開く（テスト用にも使う）。</summary>
    internal ContextMenu OpenSendMenu() => AudioSendUi.ShowSendMenu(SendButton, _viewModel.Capture.CreateSendMenu());

    private void OnSendMenu(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e) => OpenSendMenu();

    private void OnScopeTick(object? sender, EventArgs e) => _viewModel.UpdateScope();

    private void OnNotePressed(object? sender, PianoKeyEventArgs e) => _viewModel.PressKey(e.Note, e.Velocity);

    private void OnNoteReleased(object? sender, PianoKeyEventArgs e) => _viewModel.ReleaseKey(e.Note);
}
