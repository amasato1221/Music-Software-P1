using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using NAudio.Vst3;

namespace MusicSoftware.Recorder.Views.Platform;

/// <summary>VST3 プラグインの画面を表示するウィンドウ。閉じるとプラグインの画面を外して破棄する。</summary>
internal sealed class Vst3EditorWindow : Window
{
    private readonly Vst3ViewHost _viewHost;

    public Vst3EditorWindow(Vst3PluginView view, string title)
    {
        _viewHost = new Vst3ViewHost(view);
        Title = $"{title} - プラグイン画面";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = view.CanResize() ? ResizeMode.CanResize : ResizeMode.CanMinimize;
        ShowInTaskbar = false;
        Content = _viewHost;
    }

    protected override void OnClosed(EventArgs e)
    {
        // プラグインを閉じる前に画面を外す必要があるので、ウィンドウを閉じたらすぐ破棄する
        _viewHost.Dispose();
        base.OnClosed(e);
    }
}

/// <summary>プラグインの画面（Win32 の子ウィンドウ）を WPF の中に置く。</summary>
internal sealed class Vst3ViewHost : HwndHost
{
    private const int WS_CHILD = 0x40000000;
    private const int WS_VISIBLE = 0x10000000;
    private const int WS_CLIPCHILDREN = 0x02000000;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;

    private readonly Vst3PluginView _view;
    private IntPtr _child;
    private Vst3ViewSize _size;
    private bool _attached;

    public Vst3ViewHost(Vst3PluginView view)
    {
        _view = view;
        _size = view.GetSize();
        _view.Resized += OnPluginResized;
    }

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        _child = CreateWindowEx(0, "Static", "", WS_CHILD | WS_VISIBLE | WS_CLIPCHILDREN,
            0, 0, Math.Max(1, _size.Width), Math.Max(1, _size.Height), hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (_child == IntPtr.Zero)
        {
            throw new InvalidOperationException("プラグインの画面を置くウィンドウを作れませんでした。");
        }

        _view.AttachTo(_child, (float)VisualTreeHelper.GetDpi(this).DpiScaleX);
        _attached = true;
        return new HandleRef(this, _child);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        if (_attached)
        {
            _attached = false;
            _view.Resized -= OnPluginResized;
            _view.Detach();
            _view.Dispose();
        }

        DestroyWindow(hwnd.Handle);
        _child = IntPtr.Zero;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        return new Size(_size.Width / dpi.DpiScaleX, _size.Height / dpi.DpiScaleY);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (!_attached || !_view.CanResize())
        {
            return;
        }

        // 利用者がウィンドウの大きさを変えたとき、プラグインが表示できる大きさに合わせて伝える
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        int width = (int)Math.Round(sizeInfo.NewSize.Width * dpi.DpiScaleX);
        int height = (int)Math.Round(sizeInfo.NewSize.Height * dpi.DpiScaleY);
        if (width <= 0 || height <= 0 || (width == _size.Width && height == _size.Height))
        {
            return;
        }

        Vst3ViewSize fitted = _view.CheckSizeConstraint(width, height);
        _size = fitted;
        _view.SetSize(fitted.Width, fitted.Height);
        SetWindowPos(_child, IntPtr.Zero, 0, 0, fitted.Width, fitted.Height, SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    private void OnPluginResized(object? sender, Vst3ViewSize size)
    {
        // プラグインが自分で大きさを変えたとき（音色の切り替えなど）
        _size = size;
        if (_child != IntPtr.Zero)
        {
            SetWindowPos(_child, IntPtr.Zero, 0, 0, size.Width, size.Height, SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
        }

        InvalidateMeasure();
    }

    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(int exStyle, string className, string windowName, int style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
}
