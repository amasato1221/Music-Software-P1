using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MusicSoftware.Shared.Wpf.Controls;
using MusicSoftware.Synth.ViewModels;

namespace MusicSoftware.Synth.Views.Views;

/// <summary>シンセサイザーの画面。</summary>
public partial class SynthView : UserControl
{
    private readonly SynthViewModel _viewModel;
    private readonly DispatcherTimer _scopeTimer;

    /// <summary>作成する。</summary>
    public SynthView(SynthViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;

        // プリセット名の入力画面（D-03）
        viewModel.PresetNamePrompt = defaultName => PresetNameWindow.Ask(Window.GetWindow(this), defaultName);

        Keyboard.NotePressed += OnNotePressed;
        Keyboard.NoteReleased += OnNoteReleased;

        // オシロスコープは約30回／秒で更新する（表示中だけ）
        _scopeTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _scopeTimer.Tick += (_, _) => _viewModel.UpdateScope();
        Loaded += (_, _) => _scopeTimer.Start();
        Unloaded += (_, _) => _scopeTimer.Stop();
    }

    /// <summary>「送る ▾」：最後に録った音の送り先のメニューを開く。</summary>
    private void OnSendMenu(object sender, RoutedEventArgs e) =>
        AudioSendUi.ShowSendMenu(SendButton, _viewModel.Capture.CreateSendMenu());

    private void OnNotePressed(object? sender, PianoKeyEventArgs e) => _viewModel.PressKey(e.Note, e.Velocity);

    private void OnNoteReleased(object? sender, PianoKeyEventArgs e) => _viewModel.ReleaseKey(e.Note);
}
