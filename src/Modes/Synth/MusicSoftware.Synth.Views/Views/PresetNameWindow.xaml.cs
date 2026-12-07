using System.Windows;

namespace MusicSoftware.Synth.Views.Views;

/// <summary>プリセット名の入力画面（画面遷移図 D-03）。</summary>
public partial class PresetNameWindow : Window
{
    /// <summary>作成する。</summary>
    /// <param name="defaultName">最初に入れておく名前</param>
    public PresetNameWindow(string defaultName)
    {
        InitializeComponent();
        NameBox.Text = defaultName;
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    /// <summary>入力された名前</summary>
    public string EnteredName => NameBox.Text;

    /// <summary>名前を入力してもらう。キャンセルなら null。</summary>
    public static string? Ask(Window? owner, string defaultName)
    {
        var window = new PresetNameWindow(defaultName) { Owner = owner };
        return window.ShowDialog() == true ? window.EnteredName : null;
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
