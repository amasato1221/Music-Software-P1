using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MusicSoftware.Sequencer.Avalonia;

/// <summary>トラック設定（D-06）。OK なら true で閉じる。</summary>
public partial class TrackSettingsWindow : Window
{
    /// <summary>音色を指定しないときの表示</summary>
    public const string DefaultPresetLabel = "（既定）";

    /// <summary>デザイナー用（使わない）。</summary>
    public TrackSettingsWindow()
        : this(string.Empty, null, false, Array.Empty<string>())
    {
    }

    /// <summary>作成する。</summary>
    public TrackSettingsWindow(string name, string? preset, bool isDrum, IReadOnlyList<string> presets)
    {
        ArgumentNullException.ThrowIfNull(presets);
        InitializeComponent();
        NameBox.Text = name;
        PresetBox.ItemsSource = PresetItems(presets);
        PresetBox.SelectedItem = InitialPreset(preset, presets);
        DrumBox.IsChecked = isDrum;
        Opened += (_, _) => NameBox.Focus();
    }

    /// <summary>トラック名</summary>
    public string TrackName => NameBox.Text ?? string.Empty;

    /// <summary>音色（既定なら null）</summary>
    public string? Preset => ToPreset(PresetBox.SelectedItem);

    /// <summary>ドラムトラックか</summary>
    public bool IsDrum => DrumBox.IsChecked == true;

    /// <summary>音色の選択肢（先頭に「（既定）」）。</summary>
    public static IReadOnlyList<string> PresetItems(IReadOnlyList<string> presets) =>
        new[] { DefaultPresetLabel }.Concat(presets).ToList();

    /// <summary>最初に選ぶ音色。指定があり選択肢にあればそれ、それ以外は「（既定）」。</summary>
    public static string InitialPreset(string? preset, IReadOnlyList<string> presets) =>
        preset is not null && presets.Contains(preset) ? preset : DefaultPresetLabel;

    /// <summary>選んだ項目を音色にする。文字でない・「（既定）」なら null。</summary>
    public static string? ToPreset(object? selected) =>
        selected is string s && s != DefaultPresetLabel ? s : null;

    private void OnOk(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
