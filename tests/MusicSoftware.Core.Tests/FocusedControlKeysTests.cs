using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.Core.Tests;

/// <summary>Tab で選んだ部品のキーを先に部品へ渡す決まり（Issue #185）のテスト。</summary>
public class FocusedControlKeysTests
{
    [Fact]
    public void キー名がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => FocusedControlKeys.ControlHandles(FocusedControlKind.Button, null!, false, false, false, true));
        Assert.Throws<ArgumentNullException>(() => new FocusInputTracker().OnKeyDown(null!, false));
    }

    /// <summary>早く返る条件：A=Tab で選んでいない || B=Ctrl（複数条件の組み合わせ。どちらかが真ならショートカット）。</summary>
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    public void Tabで選んでいてCtrlを押していないときだけ部品へ渡す(bool byKeyboard, bool ctrl, bool expected) =>
        Assert.Equal(expected, FocusedControlKeys.ControlHandles(FocusedControlKind.Button, "Space", ctrl, false, false, byKeyboard));

    /// <summary>ボタン：!Shift &amp;&amp; !Alt &amp;&amp; キーが Space・Enter（複数条件の組み合わせ）。</summary>
    [Theory]
    [InlineData("Space", false, false, true)]
    [InlineData("Return", false, false, true)]
    [InlineData("Enter", false, false, true)]
    [InlineData("Space", true, false, false)]
    [InlineData("Space", false, true, false)]
    [InlineData("Up", false, false, false)]
    public void ボタンはSpaceとEnter(string key, bool shift, bool alt, bool expected) =>
        Assert.Equal(expected, FocusedControlKeys.ControlHandles(FocusedControlKind.Button, key, false, shift, alt, true));

    /// <summary>スライダー：!Shift &amp;&amp; !Alt &amp;&amp; 矢印・Home・End・PageUp・PageDown。</summary>
    [Theory]
    [InlineData("Left", false, false, true)]
    [InlineData("Right", false, false, true)]
    [InlineData("Up", false, false, true)]
    [InlineData("Down", false, false, true)]
    [InlineData("Home", false, false, true)]
    [InlineData("End", false, false, true)]
    [InlineData("Prior", false, false, true)]
    [InlineData("Next", false, false, true)]
    [InlineData("PageUp", false, false, true)]
    [InlineData("PageDown", false, false, true)]
    [InlineData("Up", true, false, false)]    // Shift+↑ はキーを上げるショートカット
    [InlineData("Up", false, true, false)]
    [InlineData("Space", false, false, false)] // Space は再生／一時停止
    public void スライダーは矢印など(string key, bool shift, bool alt, bool expected) =>
        Assert.Equal(expected, FocusedControlKeys.ControlHandles(FocusedControlKind.Slider, key, false, shift, alt, true));

    /// <summary>コンボボックス：!Shift &amp;&amp; (Alt ? ↑↓ : F4 か ↑↓・Home・End・PageUp・PageDown)。</summary>
    [Theory]
    [InlineData("Down", false, true, true)]
    [InlineData("Up", false, true, true)]
    [InlineData("Home", false, true, false)]
    [InlineData("F4", false, false, true)]
    [InlineData("Down", false, false, true)]
    [InlineData("Next", false, false, true)]
    [InlineData("Left", false, false, false)]  // ←→ は少し戻る・進む
    [InlineData("Down", true, false, false)]
    [InlineData("Space", false, false, false)]
    public void コンボボックスは上下とF4とAlt上下(string key, bool shift, bool alt, bool expected) =>
        Assert.Equal(expected, FocusedControlKeys.ControlHandles(FocusedControlKind.ComboBox, key, false, shift, alt, true));

    /// <summary>一覧：!Alt &amp;&amp; ↑↓・Home・End・PageUp・PageDown（Shift は選ぶ範囲を広げるので部品へ）。</summary>
    [Theory]
    [InlineData("Down", false, false, true)]
    [InlineData("Down", true, false, true)]
    [InlineData("End", true, false, true)]
    [InlineData("Down", false, true, false)]
    [InlineData("Left", false, false, false)]
    [InlineData("Space", false, false, false)]
    [InlineData("Delete", false, false, false)] // Delete は選んだ曲を外すショートカット
    public void 一覧は上下と範囲の選択(string key, bool shift, bool alt, bool expected) =>
        Assert.Equal(expected, FocusedControlKeys.ControlHandles(FocusedControlKind.List, key, false, shift, alt, true));

    [Theory]
    [InlineData("Space")]
    [InlineData("Up")]
    public void 先に受け取る部品でなければショートカット(string key) =>
        Assert.False(FocusedControlKeys.ControlHandles(FocusedControlKind.None, key, false, false, false, true));

    /// <summary>Tab の判定：キーが Tab &amp;&amp; !Ctrl（Ctrl+Tab はモードの切り替え）。押したらマウスで消える。</summary>
    [Theory]
    [InlineData("Tab", false, true)]
    [InlineData("Tab", true, false)]
    [InlineData("Space", false, false)]
    public void Tabで選んだかを覚え_マウスで押すと消える(string key, bool ctrl, bool expected)
    {
        var tracker = new FocusInputTracker();
        Assert.False(tracker.FocusedByKeyboard);
        tracker.OnKeyDown(key, ctrl);
        Assert.Equal(expected, tracker.FocusedByKeyboard);
        tracker.OnKeyDown("Space", false);   // ほかのキーでは変わらない
        Assert.Equal(expected, tracker.FocusedByKeyboard);
        tracker.OnPointerPressed();
        Assert.False(tracker.FocusedByKeyboard);
    }

    [Fact]
    public void キー割り当てにキーと速度の上げ下げと元に戻すがある_ほかと重ならない()
    {
        ShortcutCatalog catalog = ShortcutCatalog.Create(new[] { (ModeIds.Player, "プレイヤー") });
        string[] ids = { "Player.PitchUp", "Player.PitchDown", "Player.PitchReset", "Player.SpeedUp", "Player.SpeedDown", "Player.SpeedReset" };
        string[] keys = { "Up", "Down", "Home", "Right", "Left", "End" };
        for (int i = 0; i < ids.Length; i++)
        {
            ShortcutCommand command = catalog.Commands.Single(c => c.Id == ids[i]);
            Assert.Equal(ModeIds.Player, command.Scope);
            Assert.Equal(new KeyChord(keys[i], Shift: true), Assert.Single(command.DefaultKeys));
        }

        var playerKeys = catalog.Commands.Where(c => c.Scope == ModeIds.Player).SelectMany(c => c.DefaultKeys).ToList();
        Assert.Equal(playerKeys.Count, playerKeys.Distinct().Count());
    }
}
