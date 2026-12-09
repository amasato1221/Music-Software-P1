using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Shared.Wpf.Theme;

/// <summary>
/// すべてのウィンドウ（メイン・設定・各モードの小窓）に暗い地と文字色を付け、Windows のタイトルバーも暗くする。
/// WPF の暗黙のスタイル（TargetType="Window"）は Window を継承したクラスには効かないため、クラスハンドラーで付ける。
/// あわせて、親（オーナー）のある小さい窓を閉じるときに親の窓を前に出す（閉じたあとに別のアプリが前に出て、
/// メイン画面が裏に隠れるのを防ぐ。判定は <see cref="OwnerActivationRule"/>）。
/// </summary>
public static class WindowTheme
{
    private const int DwmUseImmersiveDarkMode = 20;
    private static bool _installed;

    /// <summary>親の窓を前に出す処理（テストでは差し替えて呼ばれたかを確かめる。CI では前面にできないことがあるため）</summary>
    internal static Action<Window> ActivateOwner { get; set; } = owner => owner.Activate();

    /// <summary>アプリの起動時に 1 回呼ぶ（2 回目以降は何もしない）。</summary>
    public static void Install()
    {
        if (_installed)
        {
            return;
        }

        _installed = true;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnWindowLoaded));

        // 閉じるときの処理は SizeChanged（最初の配置で必ず来る）で付ける。Loaded は、窓に Loaded の処理が1つも
        // 付いていないと WPF が送らないことがあり、クラスハンドラーだけでは来ない窓がある（パート分離の窓など）
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler(OnWindowSizeChanged));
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

    private static void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is Window window && ReferenceEquals(e.OriginalSource, window))
        {
            // 大きさが変わるたびに来るので、付け直して二重にならないようにする
            window.Closing -= OnWindowClosing;
            window.Closing += OnWindowClosing;
        }
    }

    /// <summary>
    /// 親のある窓が閉じるとき、まだ表示中のうちに親を前に出す（閉じた後では Windows が別の窓を選んだ後になる）。
    /// 表示した後（最初の SizeChanged）に付けるので、表示前に付けた窓自身の Closing の処理（取り消しを含む）より後に呼ばれる。
    /// </summary>
    internal static void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (sender is not Window window)
        {
            return;
        }

        Window? owner = window.Owner;
        bool activate = OwnerActivationRule.ShouldActivateOwner(
            hasOwner: owner is not null,
            ownerVisible: owner?.IsVisible == true,
            ownerMinimized: owner?.WindowState == WindowState.Minimized,
            modal: ComponentDispatcher.IsThreadModal,
            cancelled: e.Cancel);
        if (activate)
        {
            ActivateOwner(owner!);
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
