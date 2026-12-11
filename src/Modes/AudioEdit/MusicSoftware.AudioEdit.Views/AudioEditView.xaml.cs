using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MusicSoftware.AudioEdit.ViewModels;

namespace MusicSoftware.AudioEdit.Views;

/// <summary>オーディオ編集の画面。</summary>
public partial class AudioEditView : UserControl
{
    private readonly AudioEditViewModel _viewModel;
    private readonly DispatcherTimer _timer;

    /// <summary>作成する。</summary>
    public AudioEditView(AudioEditViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;

        // 音声ファイルを落とすと開く（編集中なら確認する）
        MusicSoftware.Shared.Wpf.Controls.FileDrop.Attach(this, files => _ = _viewModel.DropFilesAsync(files));

        // 再生位置の表示は画面が出ている間だけ更新する
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += (_, _) => _viewModel.RefreshPosition();
        Loaded += (_, _) => _timer.Start();
        Unloaded += (_, _) => _timer.Stop();
    }
}
