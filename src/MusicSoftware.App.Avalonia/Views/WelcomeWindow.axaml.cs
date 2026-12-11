using Avalonia.Controls;
using Avalonia.Interactivity;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>初回起動の「ようこそ」画面（「ヘルプ → ようこそ画面」からも開く）。WPF 版の WelcomeWindow と同じ中身。</summary>
public partial class WelcomeWindow : DialogWindow
{
    private readonly ShellViewModel? _shell;

    /// <summary>デザイナー用（選んでも何もしない）。</summary>
    public WelcomeWindow()
    {
        InitializeComponent();
        LeadText.Text = WelcomeGuide.Lead;
        ChoiceList.ItemsSource = WelcomeGuide.Items;
    }

    /// <summary>作成する。</summary>
    public WelcomeWindow(ShellViewModel shell)
        : this()
    {
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
    }

    /// <summary>選んだことを行う（画面は先に閉じる。サンプル曲の確認などはメイン画面の上に出る）。</summary>
    private void OnChoiceClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: WelcomeChoice choice })
        {
            Close(true);
            _shell?.ApplyWelcomeChoice(choice);
        }
    }

    private void OnGuideClick(object? sender, RoutedEventArgs e)
    {
        Close(true);
        _shell?.ShowUserGuideCommand.Execute(null);
    }
}
