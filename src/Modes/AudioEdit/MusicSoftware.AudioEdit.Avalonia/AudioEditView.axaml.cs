using Avalonia.Controls;
using Avalonia.Threading;
using MusicSoftware.AudioEdit.ViewModels;

namespace MusicSoftware.AudioEdit.Avalonia;

/// <summary>オーディオ編集の画面（Avalonia 版）。処理はすべて AudioEditViewModel にある。</summary>
public partial class AudioEditView : UserControl
{
    private readonly DispatcherTimer _timer;

    /// <summary>作成する（DataContext に AudioEditViewModel を後から入れる）。</summary>
    public AudioEditView()
    {
        InitializeComponent();

        // 再生位置の表示は画面が出ている間だけ更新する
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += (_, _) => OnTick();
        AttachedToVisualTree += (_, _) => _timer.Start();
        DetachedFromVisualTree += (_, _) => _timer.Stop();
    }

    /// <summary>ViewModel を指定して作成する。</summary>
    public AudioEditView(AudioEditViewModel viewModel)
        : this()
    {
        DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));

        // 音声ファイルを落とすと開く（編集中なら確認する）
        MusicSoftware.Shared.Avalonia.Input.FileDrop.Attach(this, files => _ = viewModel.DropFilesAsync(files));
    }

    /// <summary>再生位置の更新が動いているか（画面に置かれている間だけ動かす）。</summary>
    public bool IsTimerRunning => _timer.IsEnabled;

    /// <summary>タイマー1回分の処理（再生位置の表示を更新する）。ViewModel がなければ何もしない。</summary>
    internal void OnTick() => (DataContext as AudioEditViewModel)?.RefreshPosition();
}
