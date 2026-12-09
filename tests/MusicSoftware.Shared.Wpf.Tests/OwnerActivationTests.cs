using System.Windows;
using System.Windows.Threading;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.Shared.Wpf.Tests;

/// <summary>
/// 親（オーナー）のある小さい窓を閉じたとき、親の窓が前に出るか（WindowTheme.Install で付く処理）のテスト。
/// 判定の全組み合わせは Core の OwnerActivationRuleTests。ここでは本物の窓で、WPF に正しくつながっているかを確かめる。
/// 仕様は docs/tests/共通基盤_テスト仕様書.md の「小さい窓を閉じたときの親の窓」を参照。
/// </summary>
public class OwnerActivationTests
{
    /// <summary>たまっている画面の処理（Loaded・活性化など）を済ませる。</summary>
    private static void Flush()
        => Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));

    /// <summary>親を前に出す処理を差し替え、呼ばれた窓を記録しながら test を実行する（CI では本当に前面にできないことがあるため）。</summary>
    private static void WithRecorder(Action<List<Window>> test)
    {
        var activated = new List<Window>();
        Action<Window> original = WindowTheme.ActivateOwner;
        WindowTheme.ActivateOwner = activated.Add;
        try
        {
            WindowTheme.Install();
            test(activated);
        }
        finally
        {
            WindowTheme.ActivateOwner = original;
        }
    }

    private static Window NewWindow(string title) => new()
    {
        Title = title,
        Width = 200,
        Height = 150,
        ShowActivated = true,
        ShowInTaskbar = false,
        WindowStartupLocation = WindowStartupLocation.CenterScreen,
    };

    [Fact]
    public void 親のある窓を閉じる_親の窓が前に出る()
        => Sta.Run(() => WithRecorder(activated =>
        {
            Window owner = NewWindow("親");
            owner.Show();
            Flush();
            Window child = NewWindow("子");
            child.Owner = owner;
            child.Show();
            child.Activate();
            Flush();

            // 前提：子の窓が読み込み済み（Loaded で閉じるときの処理が付く）、親が表示中、モーダルでない
            Assert.True(child.IsLoaded);
            Assert.True(owner.IsVisible);
            Assert.NotEqual(WindowState.Minimized, owner.WindowState);
            Assert.False(System.Windows.Interop.ComponentDispatcher.IsThreadModal);
            Assert.Same(ThemeBrushes.Background, child.Background); // Loaded のクラスハンドラーが動いた

            string state = string.Empty;
            child.Closing += (_, e) => state = $"cancel={e.Cancel} ownerVisible={owner.IsVisible} ownerState={owner.WindowState} modal={System.Windows.Interop.ComponentDispatcher.IsThreadModal} hasOwner={child.Owner is not null}";
            child.Close();
            Flush();

            Assert.True(activated.Count == 1 && ReferenceEquals(activated[0], owner), "親を前に出す処理が呼ばれていない: " + state);
            owner.Close();
        }));

    [Fact]
    public void 閉じるのを取り消した_子の窓は残り親は前に出ない()
        => Sta.Run(() => WithRecorder(activated =>
        {
            Window owner = NewWindow("親");
            owner.Show();
            Flush();
            Window child = NewWindow("子");
            child.Owner = owner;
            bool allowClose = false;
            child.Closing += (_, e) => e.Cancel = !allowClose; // 窓自身の取り消し（表示前に付けるので先に呼ばれる）
            child.Show();
            child.Activate();
            Flush();

            child.Close();
            Flush();

            Assert.True(child.IsVisible);
            Assert.Empty(activated);
            allowClose = true;
            child.Close();
            owner.Close();
        }));

    [Fact]
    public void 親が最小化されている_最小化のまま戻さない()
        => Sta.Run(() => WithRecorder(activated =>
        {
            Window owner = NewWindow("親");
            owner.Show();
            Flush();
            Window child = NewWindow("子");
            child.Owner = owner;
            child.Show();
            Flush();
            owner.WindowState = WindowState.Minimized;
            Flush();

            child.Close();
            Flush();

            Assert.Empty(activated);
            Assert.Equal(WindowState.Minimized, owner.WindowState);
            owner.Close();
        }));

    [Fact]
    public void 親のない窓を閉じる_何も起きない()
        => Sta.Run(() => WithRecorder(activated =>
        {
            Window window = NewWindow("単独");
            window.Show();
            Flush();

            window.Close();
            Flush();

            Assert.False(window.IsVisible);
            Assert.Empty(activated);
        }));

    [Theory]
    [InlineData(false, false)] // 取り消しなし → 呼ぶ
    [InlineData(false, true)]  // 取り消しあり → 呼ばない
    [InlineData(true, false)]  // 親なし → 呼ばない
    public void 閉じるときの処理を直接呼ぶ_条件どおりに親を前に出す(bool noOwner, bool cancel)
        => Sta.Run(() => WithRecorder(activated =>
        {
            Window owner = NewWindow("親");
            owner.Show();
            Flush();
            Window child = NewWindow("子");
            if (!noOwner)
            {
                child.Owner = owner;
            }

            WindowTheme.OnWindowClosing(child, new System.ComponentModel.CancelEventArgs(cancel));

            Assert.Equal(!noOwner && !cancel ? new[] { owner } : Array.Empty<Window>(), activated);
            owner.Close();
        }));

    [Fact]
    public void 閉じるときの処理_窓でないものから呼ばれたら何もしない()
        => Sta.Run(() => WithRecorder(activated =>
        {
            WindowTheme.OnWindowClosing(new object(), new System.ComponentModel.CancelEventArgs());
            Assert.Empty(activated);
        }));
}
