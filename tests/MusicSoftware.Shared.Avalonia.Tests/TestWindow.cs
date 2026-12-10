using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>部品を 1 つ置いたウィンドウを出し、描く・マウスで操作する。</summary>
public sealed class TestWindow : IDisposable
{
    /// <summary>作成して表示する（部品は左上に置く）。</summary>
    public TestWindow(Control content, double width = 300, double height = 200)
    {
        Window = new Window { Width = width, Height = height, Content = content };
        Window.Show();
        Flush();
    }

    /// <summary>ウィンドウ</summary>
    public Window Window { get; }

    /// <summary>今の画面を描く（Render を通す）。</summary>
    public void Render()
    {
        Flush();
        Assert.NotNull(Window.CaptureRenderedFrame());
    }

    /// <summary>たまった画面の処理を進める。</summary>
    public static void Flush() => Dispatcher.UIThread.RunJobs();

    /// <summary>押す。</summary>
    public void Down(double x, double y, MouseButton button = MouseButton.Left, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.MouseDown(new Point(x, y), button, modifiers);
        Flush();
    }

    /// <summary>動かす。</summary>
    public void Move(double x, double y, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.MouseMove(new Point(x, y), modifiers);
        Flush();
    }

    /// <summary>離す。</summary>
    public void Up(double x, double y, MouseButton button = MouseButton.Left)
    {
        Window.MouseUp(new Point(x, y), button);
        Flush();
    }

    /// <summary>ホイールを回す。</summary>
    public void Wheel(double x, double y, double deltaY, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.MouseWheel(new Point(x, y), new Vector(0, deltaY), modifiers);
        Flush();
    }

    /// <inheritdoc />
    public void Dispose() => Window.Close();
}
