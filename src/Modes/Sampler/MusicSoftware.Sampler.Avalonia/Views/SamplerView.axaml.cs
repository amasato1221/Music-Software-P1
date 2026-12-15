using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using MusicSoftware.Sampler.ViewModels;

namespace MusicSoftware.Sampler.Avalonia.Views;

/// <summary>サンプラーの画面（Avalonia 版）。</summary>
public partial class SamplerView : UserControl
{
    private readonly SamplerViewModel _viewModel;
    private int _mousePad = -1;
    private bool _updatingStyle;

    // ドラッグで入れ替え・コピーするときの、押し始めたパッド（押していなければ -1）。
    // 別のパッドの上で離したことが、動かした印になる
    private int _dragFrom = -1;

    /// <summary>画面の設計（プレビュー）用。実際には使わない。</summary>
    public SamplerView()
    {
        InitializeComponent();
        _viewModel = null!;
    }

    /// <summary>作成する。</summary>
    public SamplerView(SamplerViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;

        // 音声ファイルは選択中のパッドから順に読み込む
        MusicSoftware.Shared.Avalonia.Input.FileDrop.Attach(this, files => _viewModel.DropFiles(files));
        PianoKeys.NotePressed += (_, e) => _viewModel.PressNote(e.Note, e.Velocity);
        PianoKeys.NoteReleased += (_, e) => _viewModel.ReleaseNote(e.Note);

        // 鳴らし方のラジオボタンは ViewModel の IsKeyboardStyle（鍵盤か）を表す。
        // 2つとも画面の後ろで合わせる（片方だけバインドすると、グループで外れた側の書き戻しが重なるため）
        ApplyPlayStyle();
        PadStyleRadio.IsCheckedChanged += OnPlayStyleChanged;
        KeyboardStyleRadio.IsCheckedChanged += OnPlayStyleChanged;

        // 表示中だけ ViewModel の変化を受け取る（画面を作り直しても購読が残らないように）
        AttachedToVisualTree += (_, _) =>
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            ApplyPlayStyle();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            ReleaseMousePad();
        };
    }

    /// <summary>マウスで押しているパッド（テスト用。なければ -1）</summary>
    internal int MousePad => _mousePad;

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SamplerViewModel.IsKeyboardStyle))
        {
            ApplyPlayStyle();
        }
    }

    /// <summary>ViewModel の鳴らし方をラジオボタンに写す。</summary>
    private void ApplyPlayStyle()
    {
        _updatingStyle = true;
        try
        {
            KeyboardStyleRadio.IsChecked = _viewModel.IsKeyboardStyle;
            PadStyleRadio.IsChecked = !_viewModel.IsKeyboardStyle;
        }
        finally
        {
            _updatingStyle = false;
        }
    }

    /// <summary>選ばれた側のラジオボタンを ViewModel に写す（外れた側と、写している最中は何もしない）。</summary>
    private void OnPlayStyleChanged(object? sender, RoutedEventArgs e)
    {
        // 購読しているのは2つのラジオボタンだけ
        var radio = (RadioButton)sender!;
        if (!_updatingStyle && radio.IsChecked == true)
        {
            _viewModel.IsKeyboardStyle = ReferenceEquals(radio, KeyboardStyleRadio);
        }
    }

    private void OnPadPressed(object? sender, PointerPressedEventArgs e)
    {
        // 購読しているのはパッドの枠だけ（中身はパッドの ViewModel。作り直しの途中などで違うときは何もしない）
        var control = (Control)sender!;
        if (control.DataContext is PadViewModel pad
            && e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
        {
            ReleaseMousePad();
            _mousePad = pad.Index;
            _dragFrom = pad.Index;
            _viewModel.PressPad(pad.Index);
            e.Handled = true;
        }
    }

    private void OnPadReleased(object? sender, PointerReleasedEventArgs e)
    {
        ReleaseMousePad();
        int from = _dragFrom;
        _dragFrom = -1;
        int target = PadAt(e.GetPosition(this));
        if (from >= 0 && target >= 0 && target != from)
        {
            // 別のパッドの上で離したら入れ替え、Ctrl（Mac は command も）を押していたらコピー
            bool copy = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
            DropPad(from, target, copy);
        }
    }

    /// <summary>ドラッグで落とした（テスト用に分けている）。</summary>
    internal bool DropPad(int from, int to, bool copy) => _viewModel.DropPad(from, to, copy);

    /// <summary>画面上の位置にあるパッドの番号（なければ -1）。押したパッドが捕まえているため、離した位置から探し直す。</summary>
    internal int PadAt(Point position)
    {
        Visual? hit = this.GetVisualAt(position);
        for (Visual? v = hit; v is not null; v = v.GetVisualParent())
        {
            if (v is Border border && border.Classes.Contains("pad") && border.DataContext is PadViewModel pad)
            {
                return pad.Index;
            }
        }

        return -1;
    }

    private void OnPadContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        // 購読しているのはパッドの枠だけ
        var control = (Control)sender!;
        if (control.DataContext is not PadViewModel pad)
        {
            return;
        }

        var menu = new ContextMenu { ItemsSource = BuildMenuItems(pad.Index) };
        control.ContextMenu = menu;
        menu.Open(control);
        e.Handled = true;
    }

    /// <summary>右クリックメニューの項目を作る（テスト用に分けている）。</summary>
    internal IReadOnlyList<MenuItem> BuildMenuItems(int pad) =>
        _viewModel.BuildPadMenu(pad).Select(item =>
        {
            var menuItem = new MenuItem { Header = item.Header, IsEnabled = item.IsEnabled };
            Action run = item.Run;
            menuItem.Click += (_, _) => run();
            return menuItem;
        }).ToArray();

    private void OnPanReset(object? sender, TappedEventArgs e)
    {
        _viewModel.Pan = 0;
        e.Handled = true;
    }

    private void OnPadExited(object? sender, PointerEventArgs e) => ReleaseMousePad();

    private void OnPadCaptureLost(object? sender, PointerCaptureLostEventArgs e) => ReleaseMousePad();

    private void ReleaseMousePad()
    {
        if (_mousePad >= 0)
        {
            _viewModel.ReleasePad(_mousePad);
            _mousePad = -1;
        }
    }
}
