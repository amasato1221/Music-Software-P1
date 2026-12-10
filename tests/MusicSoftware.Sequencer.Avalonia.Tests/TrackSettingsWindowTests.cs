using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>トラック設定（D-06）のテスト。</summary>
public class TrackSettingsWindowTests
{
    private static readonly string[] Presets = { "ピアノ", "ベース" };

    [Fact]
    public void 音色の選択肢は先頭に既定() =>
        Assert.Equal(new[] { TrackSettingsWindow.DefaultPresetLabel, "ピアノ", "ベース" }, TrackSettingsWindow.PresetItems(Presets));

    // 指定がある ∧ 選択肢にある
    [Theory]
    [InlineData("ベース", "ベース")]
    [InlineData("ギター", TrackSettingsWindow.DefaultPresetLabel)]
    [InlineData(null, TrackSettingsWindow.DefaultPresetLabel)]
    public void 最初に選ぶ音色(string? preset, string expected) =>
        Assert.Equal(expected, TrackSettingsWindow.InitialPreset(preset, Presets));

    // 文字である ∧ 既定でない
    [Theory]
    [InlineData("ピアノ", "ピアノ")]
    [InlineData(TrackSettingsWindow.DefaultPresetLabel, null)]
    [InlineData(null, null)]
    [InlineData(3, null)]
    public void 選んだ項目を音色にする(object? selected, string? expected) =>
        Assert.Equal(expected, TrackSettingsWindow.ToPreset(selected));

    [Fact]
    public void 初めの値を出しOKとキャンセルで閉じる() => Ui.Run(() =>
    {
        var owner = new Window();
        owner.Show();
        var dialog = new TrackSettingsWindow("ベース", "ベース", true, Presets);
        Assert.Equal("ベース", dialog.TrackName);
        Assert.Equal("ベース", dialog.Preset);
        Assert.True(dialog.IsDrum);
        Task<bool> result = dialog.ShowDialog<bool>(owner);
        TestWindow.Flush();
        dialog.FindControl<TextBox>("NameBox")!.Text = "新しい名前";
        dialog.FindControl<ComboBox>("PresetBox")!.SelectedIndex = 0;
        dialog.FindControl<CheckBox>("DrumBox")!.IsChecked = false;
        dialog.FindControl<Button>("OkButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        TestWindow.Flush();
        Assert.True(result.IsCompleted);
        Assert.True(result.Result);
        Assert.Equal("新しい名前", dialog.TrackName);
        Assert.Null(dialog.Preset);
        Assert.False(dialog.IsDrum);

        var cancel = new TrackSettingsWindow("A", null, false, Presets);
        Task<bool> cancelled = cancel.ShowDialog<bool>(owner);
        TestWindow.Flush();
        cancel.FindControl<TextBox>("NameBox")!.Text = null;
        Assert.Equal(string.Empty, cancel.TrackName);
        cancel.FindControl<Button>("CancelButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        TestWindow.Flush();
        Assert.False(cancelled.Result);
        owner.Close();

        // デザイナー用
        Assert.Equal(string.Empty, new TrackSettingsWindow().TrackName);
        Assert.Throws<ArgumentNullException>(() => new TrackSettingsWindow("A", null, false, null!));
    });
}
