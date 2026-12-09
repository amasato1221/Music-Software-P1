using System.Windows;
using System.Windows.Media;
using AvalonDock.Themes;
using MusicSoftware.Shared.Wpf.Theme;
using Keys = AvalonDock.Themes.VS2013.Themes.ResourceKeys;

namespace MusicSoftware.App.Docking;

/// <summary>
/// ドッキング部品（AvalonDock）の配色。部品付属の暗い配色（VS2013 Dark）を土台に、
/// アプリの DAW 風の色（ThemeBrushes）で上書きする（詳細設計書 2.11・2.13）。
/// </summary>
internal static class DockTheme
{
    private const string BaseThemeUri = "pack://application:,,,/AvalonDock.Themes.VS2013;component/DarkTheme.xaml";

    /// <summary>配色を作る（ドッキング部品の Theme に入れる。切り離したウィンドウにも同じ配色が付く）。</summary>
    public static Theme Create()
    {
        var dictionary = new ResourceDictionary();
        dictionary.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(BaseThemeUri, UriKind.Absolute) });

        // 全体の地・枠
        Set(dictionary, Keys.ControlAccentBrushKey, ThemeBrushes.Accent);
        dictionary[Keys.ControlAccentColorKey] = ThemeBrushes.Accent.Color;
        Set(dictionary, Keys.Background, ThemeBrushes.Background);
        Set(dictionary, Keys.PanelBorderBrush, ThemeBrushes.Border);
        Set(dictionary, Keys.TabBackground, ThemeBrushes.Background);

        // モード画面のタブ（今までのモードのタブと同じく、選択中はアクセント色）
        Set(dictionary, Keys.DocumentWellTabSelectedActiveBackground, ThemeBrushes.Accent);
        Set(dictionary, Keys.DocumentWellTabSelectedActiveText, ThemeBrushes.TextOnLight);
        Set(dictionary, Keys.DocumentWellTabSelectedInactiveBackground, ThemeBrushes.SurfaceRaised);
        Set(dictionary, Keys.DocumentWellTabSelectedInactiveText, ThemeBrushes.Text);
        Set(dictionary, Keys.DocumentWellTabUnselectedBackground, ThemeBrushes.Control);
        Set(dictionary, Keys.DocumentWellTabUnselectedText, ThemeBrushes.TextDim);
        Set(dictionary, Keys.DocumentWellTabUnselectedHoveredBackground, ThemeBrushes.ControlHover);
        Set(dictionary, Keys.DocumentWellTabUnselectedHoveredText, ThemeBrushes.Text);
        Set(dictionary, Keys.DocumentWellOverflowButtonDefaultGlyph, ThemeBrushes.Text);
        Set(dictionary, Keys.DocumentWellOverflowButtonHoveredBackground, ThemeBrushes.ControlHover);
        Set(dictionary, Keys.DocumentWellOverflowButtonHoveredBorder, ThemeBrushes.BorderLight);
        Set(dictionary, Keys.DocumentWellOverflowButtonHoveredGlyph, ThemeBrushes.Text);
        Set(dictionary, Keys.DocumentWellOverflowButtonPressedBackground, ThemeBrushes.ControlPressed);
        Set(dictionary, Keys.DocumentWellOverflowButtonPressedBorder, ThemeBrushes.BorderLight);
        Set(dictionary, Keys.DocumentWellOverflowButtonPressedGlyph, ThemeBrushes.Text);

        // パネルの見出し
        Set(dictionary, Keys.ToolWindowCaptionActiveBackground, ThemeBrushes.Accent);
        Set(dictionary, Keys.ToolWindowCaptionActiveText, ThemeBrushes.TextOnLight);
        Set(dictionary, Keys.ToolWindowCaptionActiveGrip, ThemeBrushes.TextOnLight);
        Set(dictionary, Keys.ToolWindowCaptionInactiveBackground, ThemeBrushes.SurfaceRaised);
        Set(dictionary, Keys.ToolWindowCaptionInactiveText, ThemeBrushes.Text);
        Set(dictionary, Keys.ToolWindowCaptionInactiveGrip, ThemeBrushes.Border);
        Set(dictionary, Keys.ToolWindowCaptionButtonActiveGlyph, ThemeBrushes.TextOnLight);
        Set(dictionary, Keys.ToolWindowCaptionButtonActiveHoveredBackground, ThemeBrushes.ControlHover);
        Set(dictionary, Keys.ToolWindowCaptionButtonActiveHoveredBorder, ThemeBrushes.BorderLight);
        Set(dictionary, Keys.ToolWindowCaptionButtonActiveHoveredGlyph, ThemeBrushes.Text);
        Set(dictionary, Keys.ToolWindowCaptionButtonActivePressedBackground, ThemeBrushes.ControlPressed);
        Set(dictionary, Keys.ToolWindowCaptionButtonActivePressedBorder, ThemeBrushes.BorderLight);
        Set(dictionary, Keys.ToolWindowCaptionButtonActivePressedGlyph, ThemeBrushes.Text);
        Set(dictionary, Keys.ToolWindowCaptionButtonInactiveGlyph, ThemeBrushes.TextDim);
        Set(dictionary, Keys.ToolWindowCaptionButtonInactiveHoveredBackground, ThemeBrushes.ControlHover);
        Set(dictionary, Keys.ToolWindowCaptionButtonInactiveHoveredBorder, ThemeBrushes.BorderLight);
        Set(dictionary, Keys.ToolWindowCaptionButtonInactiveHoveredGlyph, ThemeBrushes.Text);
        Set(dictionary, Keys.ToolWindowCaptionButtonInactivePressedBackground, ThemeBrushes.ControlPressed);
        Set(dictionary, Keys.ToolWindowCaptionButtonInactivePressedBorder, ThemeBrushes.BorderLight);
        Set(dictionary, Keys.ToolWindowCaptionButtonInactivePressedGlyph, ThemeBrushes.Text);

        // パネルを重ねたときの下のタブ
        Set(dictionary, Keys.ToolWindowTabSelectedActiveBackground, ThemeBrushes.Surface);
        Set(dictionary, Keys.ToolWindowTabSelectedActiveText, ThemeBrushes.Accent);
        Set(dictionary, Keys.ToolWindowTabSelectedInactiveBackground, ThemeBrushes.Surface);
        Set(dictionary, Keys.ToolWindowTabSelectedInactiveText, ThemeBrushes.Text);
        Set(dictionary, Keys.ToolWindowTabUnselectedBackground, ThemeBrushes.Background);
        Set(dictionary, Keys.ToolWindowTabUnselectedText, ThemeBrushes.TextDim);
        Set(dictionary, Keys.ToolWindowTabUnselectedHoveredBackground, ThemeBrushes.ControlHover);
        Set(dictionary, Keys.ToolWindowTabUnselectedHoveredText, ThemeBrushes.Text);

        // 自動で隠したパネルの見出し（画面の端に並ぶもの）
        Set(dictionary, Keys.AutoHideTabDefaultBackground, ThemeBrushes.Surface);
        Set(dictionary, Keys.AutoHideTabDefaultBorder, ThemeBrushes.Border);
        Set(dictionary, Keys.AutoHideTabDefaultText, ThemeBrushes.TextDim);
        Set(dictionary, Keys.AutoHideTabHoveredBackground, ThemeBrushes.ControlHover);
        Set(dictionary, Keys.AutoHideTabHoveredBorder, ThemeBrushes.Accent);
        Set(dictionary, Keys.AutoHideTabHoveredText, ThemeBrushes.Text);

        // 切り離したウィンドウ・画面の一覧（Ctrl+Tab）・置き場所の目印
        Set(dictionary, Keys.FloatingDocumentWindowBackground, ThemeBrushes.Background);
        Set(dictionary, Keys.FloatingDocumentWindowBorder, ThemeBrushes.Accent);
        Set(dictionary, Keys.FloatingToolWindowBackground, ThemeBrushes.Background);
        Set(dictionary, Keys.FloatingToolWindowBorder, ThemeBrushes.Border);
        Set(dictionary, Keys.NavigatorWindowBackground, ThemeBrushes.Surface);
        Set(dictionary, Keys.NavigatorWindowForeground, ThemeBrushes.Text);
        Set(dictionary, Keys.NavigatorWindowSelectedBackground, ThemeBrushes.AccentSoft);
        Set(dictionary, Keys.NavigatorWindowSelectedText, ThemeBrushes.Text);
        Set(dictionary, Keys.PreviewBoxBackgroundBrushKey, ThemeBrushes.AccentSoft);
        Set(dictionary, Keys.PreviewBoxBorderBrushKey, ThemeBrushes.Accent);

        return new AppDockTheme(dictionary);
    }

    // 部品の配色の入れ物（DictionaryTheme はそのままでは作れないため受け皿を作る）
    private sealed class AppDockTheme(ResourceDictionary dictionary) : DictionaryTheme(dictionary);

    private static void Set(ResourceDictionary dictionary, object key, Brush brush) => dictionary[key] = brush;
}
