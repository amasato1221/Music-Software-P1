using System.Windows;
using System.Windows.Controls;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Views;

/// <summary>初回起動の「ようこそ」画面（「ヘルプ → ようこそ画面」からも開く）。</summary>
public partial class WelcomeWindow : Window
{
    private readonly ShellViewModel _shell;

    /// <summary>作成する。</summary>
    public WelcomeWindow(ShellViewModel shell)
    {
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        InitializeComponent();
        Title = WelcomeGuide.Title;
        LeadText.Text = WelcomeGuide.Lead;
        ChoiceList.ItemsSource = WelcomeGuide.Items;
    }

    /// <summary>選んだことを行う（画面は先に閉じる。サンプル曲の確認などはメイン画面の上に出る）。</summary>
    private void OnChoiceClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WelcomeChoice choice })
        {
            Close();
            _shell.ApplyWelcomeChoice(choice);
        }
    }

    private void OnGuideClick(object sender, RoutedEventArgs e)
    {
        Close();
        _shell.ShowUserGuideCommand.Execute(null);
    }
}
