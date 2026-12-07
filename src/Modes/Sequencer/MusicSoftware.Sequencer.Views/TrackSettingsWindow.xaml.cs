using System.Windows;

namespace MusicSoftware.Sequencer.Views;

/// <summary>トラック設定（D-06）。</summary>
public partial class TrackSettingsWindow : Window
{
    private const string DefaultPresetLabel = "（既定）";

    /// <summary>作成する。</summary>
    public TrackSettingsWindow(string name, string? preset, bool isDrum, IReadOnlyList<string> presets)
    {
        InitializeComponent();
        NameBox.Text = name;
        PresetBox.Items.Add(DefaultPresetLabel);
        foreach (string p in presets)
        {
            PresetBox.Items.Add(p);
        }

        PresetBox.SelectedItem = preset is not null && presets.Contains(preset) ? preset : DefaultPresetLabel;
        DrumBox.IsChecked = isDrum;
        Loaded += (_, _) => NameBox.Focus();
    }

    /// <summary>トラック名</summary>
    public string TrackName => NameBox.Text;

    /// <summary>音色（既定なら null）</summary>
    public string? Preset => PresetBox.SelectedItem is string s && s != DefaultPresetLabel ? s : null;

    /// <summary>ドラムトラックか</summary>
    public bool IsDrum => DrumBox.IsChecked == true;

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
