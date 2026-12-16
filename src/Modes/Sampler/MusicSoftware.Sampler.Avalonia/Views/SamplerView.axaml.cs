using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using MusicSoftware.Sampler.ViewModels;

namespace MusicSoftware.Sampler.Avalonia.Views;

/// <summary>サンプラーの画面（Avalonia 版）。</summary>
public partial class SamplerView : UserControl
{
    private readonly SamplerViewModel _viewModel;
    private int _mousePad = -1;
    private bool _updatingStyle;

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
            _viewModel.PressPad(pad.Index);
            e.Handled = true;
        }
    }

    private void OnPadReleased(object? sender, PointerReleasedEventArgs e) => ReleaseMousePad();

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
