using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using MusicSoftware.Shared.Avalonia.Services;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Synth.Avalonia.Views;

/// <summary>プリセット名の入力画面（画面遷移図 D-03。WPF 版の PresetNameWindow と同じ）。</summary>
public sealed class PresetNameWindow : Window
{
    /// <summary>入力できる文字数</summary>
    public const int MaxNameLength = 40;

    private bool _accepted;

    /// <summary>作成する。</summary>
    /// <param name="defaultName">最初に入れておく名前</param>
    public PresetNameWindow(string defaultName)
    {
        Title = "プリセットの保存";
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        NameBox = new TextBox { MaxLength = MaxNameLength, Text = defaultName };
        OkButton = new Button { Content = "OK", Width = 80, IsDefault = true };
        CancelButton = new Button { Content = "キャンセル", Width = 80, Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
        OkButton.Click += (_, _) => Accept();
        CancelButton.Click += (_, _) => Close();

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(OkButton);
        buttons.Children.Add(CancelButton);

        var panel = new StackPanel { Margin = new Thickness(16), MinWidth = 320 };
        panel.Children.Add(new TextBlock { Text = "プリセット名を入力してください", Margin = new Thickness(0, 0, 0, 8) });
        panel.Children.Add(NameBox);
        panel.Children.Add(new TextBlock
        {
            Text = "（40文字まで。\\ / : * ? \" < > | は使えません）",
            Foreground = ThemeBrushes.TextDim,
            Margin = new Thickness(0, 4, 0, 0),
        });
        panel.Children.Add(buttons);
        Content = panel;

        Opened += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
            AnyOpened?.Invoke(this, EventArgs.Empty);
        };
    }

    /// <summary>どれかの入力画面が開いた（テストで、開いた画面を操作するために使う）。</summary>
    internal static event EventHandler? AnyOpened;

    /// <summary>名前の入力欄</summary>
    internal TextBox NameBox { get; }

    /// <summary>OK ボタン</summary>
    internal Button OkButton { get; }

    /// <summary>キャンセルボタン</summary>
    internal Button CancelButton { get; }

    /// <summary>入力された名前</summary>
    public string EnteredName => NameBox.Text ?? string.Empty;

    /// <summary>結果。OK なら入力された名前、キャンセル・閉じるボタン・Esc なら null。</summary>
    public string? Result => _accepted ? EnteredName : null;

    /// <summary>名前を入力してもらう（終わるまで待つ）。キャンセルなら null。</summary>
    /// <param name="owner">親のウィンドウ（null なら親なしで出す）</param>
    /// <param name="defaultName">最初に入れておく名前</param>
    public static string? Ask(Window? owner, string defaultName) =>
        ModalRunner.Run(() => new PresetNameWindow(defaultName).ShowAsync(owner));

    /// <summary>表示して、閉じたら結果を返す。親があればその上にモーダルで出す。</summary>
    internal async Task<string?> ShowAsync(Window? owner)
    {
        if (owner is not null)
        {
            await ShowDialog(owner);
        }
        else
        {
            var closed = new TaskCompletionSource();
            Closed += (_, _) => closed.TrySetResult();
            Show();
            await closed.Task;
        }

        return Result;
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // 入力欄などが先に処理した（Handled の）キーはここへ来ない
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void Accept()
    {
        _accepted = true;
        Close();
    }
}
