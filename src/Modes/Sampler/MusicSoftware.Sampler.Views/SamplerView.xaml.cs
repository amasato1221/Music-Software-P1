using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MusicSoftware.Sampler.ViewModels;
using MusicSoftware.Shared.Wpf.Controls;

namespace MusicSoftware.Sampler.Views;

/// <summary>サンプラーの画面。</summary>
public partial class SamplerView : UserControl
{
    private readonly SamplerViewModel _viewModel;
    private int _mousePad = -1;

    // ドラッグで入れ替え・コピーするときの、押し始めたパッド（押していなければ -1）。
    // 別のパッドの上で離したことが、動かした印になる
    private int _dragFrom = -1;

    /// <summary>作成する。</summary>
    public SamplerView(SamplerViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;

        // 音声ファイルは選択中のパッドから順に読み込む
        MusicSoftware.Shared.Wpf.Controls.FileDrop.Attach(this, files => _viewModel.DropFiles(files));
        Keyboard.NotePressed += (_, e) => _viewModel.PressNote(e.Note, e.Velocity);
        Keyboard.NoteReleased += (_, e) => _viewModel.ReleaseNote(e.Note);

        // パッドのラジオボタンは「鍵盤でない」ことを表す（片方だけ ViewModel に結びつける）
        PadStyleRadio.IsChecked = !viewModel.IsKeyboardStyle;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;

        // パッドの外で離したときもドラッグを終える（ほかの部品が処理した離す操作も受け取る）
        AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, _) => _dragFrom = -1), handledEventsToo: true);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SamplerViewModel.IsKeyboardStyle))
        {
            PadStyleRadio.IsChecked = !_viewModel.IsKeyboardStyle;
        }
    }

    private void OnPadStyleChecked(object sender, RoutedEventArgs e) => _viewModel.IsKeyboardStyle = false;

    private void OnPadDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: int pad })
        {
            ReleaseMousePad();
            _mousePad = pad;
            _dragFrom = pad;
            _viewModel.PressPad(pad);
            e.Handled = true;
        }
    }

    private void OnPadUp(object sender, MouseButtonEventArgs e)
    {
        ReleaseMousePad();
        if (sender is FrameworkElement { Tag: int target } && _dragFrom >= 0 && target != _dragFrom)
        {
            // 別のパッドの上で離したら入れ替え、Ctrl を押していたらコピー
            bool copy = (System.Windows.Input.Keyboard.Modifiers & ModifierKeys.Control) != 0;
            _viewModel.DropPad(_dragFrom, target, copy);
        }

        _dragFrom = -1;
    }

    private void OnPadMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: int pad, ContextMenu: { } menu })
        {
            return;
        }

        menu.Items.Clear();
        foreach (PadMenuItem item in _viewModel.BuildPadMenu(pad))
        {
            var menuItem = new MenuItem { Header = item.Header, IsEnabled = item.IsEnabled };
            Action run = item.Run;
            menuItem.Click += (_, _) => run();
            menu.Items.Add(menuItem);
        }
    }

    private void OnPanReset(object sender, MouseButtonEventArgs e)
    {
        _viewModel.Pan = 0;
        e.Handled = true;
    }

    private void OnPadLeave(object sender, MouseEventArgs e) => ReleaseMousePad();

    private void ReleaseMousePad()
    {
        if (_mousePad >= 0)
        {
            _viewModel.ReleasePad(_mousePad);
            _mousePad = -1;
        }
    }
}
