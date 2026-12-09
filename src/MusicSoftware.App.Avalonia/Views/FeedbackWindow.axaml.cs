using Avalonia.Controls;
using Avalonia.Media.Imaging;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Shared.Avalonia.Services;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>「意見・要望を送る」画面。送れたら true を返して閉じる。</summary>
public partial class FeedbackWindow : DialogWindow
{
    /// <summary>送るもの・送らないものの説明（WPF 版の「Windows」を OS によらない書き方にした）</summary>
    internal const string Privacy =
        "送信を押したときだけ送ります。送るもの：入力した内容、選んだ添付、アプリと OS の版。ユーザー名・PC 名・IP アドレス、本文やログ中のファイルの場所（拡張子だけ残します）は送りません。送り先は作成者だけが見られる不具合管理サービス（Sentry）です。";

    private readonly FeedbackViewModel? _vm;

    /// <summary>デザイナー用。</summary>
    public FeedbackWindow()
    {
        InitializeComponent();
        PrivacyText.Text = Privacy;
    }

    /// <summary>作成する。</summary>
    public FeedbackWindow(FeedbackViewModel vm)
        : this()
    {
        _vm = vm ?? throw new ArgumentNullException(nameof(vm));
        DataContext = vm;
        ScreenshotImage.Source = ToImage(vm.Screenshot);
        BuildKinds(vm);
        vm.Sent += async (_, _) =>
        {
            await MessageWindow.ShowAsync(this, Title ?? string.Empty, "送信しました。ご意見ありがとうございます。", MessageKind.Information);
            Close(true);
        };
        Opened += (_, _) => MessageInput.Focus();
    }

    /// <summary>種類のラジオボタン（選ぶと ViewModel の種類を変える）。</summary>
    internal IReadOnlyList<RadioButton> KindButtons => KindPanel.Children.OfType<RadioButton>().ToList();

    private void BuildKinds(FeedbackViewModel vm)
    {
        foreach (FeedbackKindOption option in vm.Kinds)
        {
            var button = new RadioButton
            {
                GroupName = "FeedbackKind",
                Content = option.Label,
                Margin = new global::Avalonia.Thickness(0, 0, 16, 0),
                IsChecked = ReferenceEquals(option, vm.SelectedKind),
            };
            button.IsCheckedChanged += (_, _) =>
            {
                if (button.IsChecked == true)
                {
                    vm.SelectedKind = option;
                }
            };
            KindPanel.Children.Add(button);
        }
    }

    /// <summary>PNG を画像にする。なければ null。</summary>
    internal static Bitmap? ToImage(byte[]? png) => png is null ? null : new Bitmap(new MemoryStream(png));
}
