using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace MusicSoftware.Shared.Wpf.Theme;

/// <summary>
/// すべてのウィンドウ（メイン・設定・各モードの小窓）に暗い地と文字色を付け、Windows のタイトルバーも暗くする。
/// WPF の暗黙のスタイル（TargetType="Window"）は Window を継承したクラスには効かないため、クラスハンドラーで付ける。
/// </summary>
public static class WindowTheme
{
    private const int DwmUseImmersiveDarkMode = 20;
    private static bool _installed;

    /// <summary>アプリの起動時に 1 回呼ぶ（2 回目以降は何もしない）。</summary>
    public static void Install()
    {
        if (_installed)
        {
            return;
        }

        _installed = true;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnWindowLoaded));
    }

    /// <summary>ウィンドウに配色を付ける（Install していないウィンドウにも使える）。</summary>
    public static void Apply(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.ReadLocalValue(Window.BackgroundProperty) == DependencyProperty.UnsetValue)
        {
            window.Background = ThemeBrushes.Background;
        }

        if (window.ReadLocalValue(Window.ForegroundProperty) == DependencyProperty.UnsetValue)
        {
            window.Foreground = ThemeBrushes.Text;
        }

        UseDarkTitleBar(window);
    }

    private static void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is Window window && ReferenceEquals(e.OriginalSource, window))
        {
            Apply(window);
        }
    }

    private static void UseDarkTitleBar(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        int on = 1;
        try
        {
            // Windows 10 1809 より前では効かない（戻り値のエラーは無視して明るいタイトルバーのままにする）
            _ = DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkMode, ref on, sizeof(int));
        }
        catch (DllNotFoundException)
        {
            // dwmapi が無い環境（通常の Windows ではない）
        }
        catch (EntryPointNotFoundException)
        {
            // 古い Windows
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
