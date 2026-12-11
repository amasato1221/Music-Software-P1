namespace MusicSoftware.ManualBuilder.Tests;

/// <summary>OS ごとの書き分け（テスト仕様書 2.2）。</summary>
public class PlatformTextTests
{
    private const string Text = "共通\n::: windows\nW の文\n:::\n::: mac\nM の文\n:::\n終わり";

    [Theory]
    [InlineData(TargetPlatform.Windows, "共通\nW の文\n終わり\n")]
    [InlineData(TargetPlatform.Mac, "共通\nM の文\n終わり\n")]
    public void その_OS_の区切りだけ残す(TargetPlatform platform, string expected) =>
        Assert.Equal(expected, PlatformText.Apply(Text, platform, "1.0", "a.md"));

    [Fact]
    public void 改行がCRLFでも読める() =>
        Assert.Equal("共通\nW\n", PlatformText.Apply("共通\r\n::: windows\r\nW\r\n:::\r\n::: mac\r\nM\r\n:::", TargetPlatform.Windows, "1", "a.md"));

    [Theory]
    [InlineData(TargetPlatform.Mac, "::: screen x\n1 a b\n:::\nあと\n")]
    [InlineData(TargetPlatform.Windows, "あと\n")]
    public void 区切りの中の写真の指定は閉じを数えて区別する(TargetPlatform platform, string expected)
    {
        string text = "::: mac\n::: screen x\n1 a b\n:::\n:::\nあと";
        Assert.Equal(expected, PlatformText.Apply(text, platform, "1", "a.md"));
    }

    [Theory]
    [InlineData(TargetPlatform.Windows, "Ctrl+Z / Alt / Windows / 0.14.0")]
    [InlineData(TargetPlatform.Mac, "⌘+Z / option / Mac / 0.14.0")]
    public void 置き換え(TargetPlatform platform, string expected) =>
        Assert.Equal(expected + "\n", PlatformText.Apply("{{Ctrl}}+Z / {{Alt}} / {{OS}} / {{版}}", platform, "0.14.0", "a.md"));

    [Fact]
    public void 知らない置き換えはエラー()
    {
        var ex = Assert.Throws<ManualException>(() => PlatformText.Apply("a\n{{Shift}}", TargetPlatform.Mac, "1", "a.md"));
        Assert.Equal("a.md 2 行目：知らない置き換え {{Shift}} です。", ex.Message);
    }

    [Theory]
    [InlineData("Ctrx")]   // 置き換えと同じ長さの別の名前（4・3・2・1 文字）
    [InlineData("Alx")]
    [InlineData("OX")]
    [InlineData("板")]
    [InlineData("Shift+")]
    public void 似た名前の置き換えもエラー(string token) =>
        Assert.Throws<ManualException>(() => PlatformText.Apply("{{" + token + "}}", TargetPlatform.Windows, "1", "a.md"));

    [Fact]
    public void 区切りの入れ子はエラー()
    {
        var ex = Assert.Throws<ManualException>(() => PlatformText.Apply("::: mac\n::: windows\n:::\n:::", TargetPlatform.Mac, "1", "a.md"));
        Assert.Contains("2 行目", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void 閉じ忘れはエラー()
    {
        var ex = Assert.Throws<ManualException>(() => PlatformText.Apply("::: windows\nW", TargetPlatform.Mac, "1", "a.md"));
        Assert.Equal("a.md：OS の区切り（::: windows）が閉じられていません。", ex.Message);
    }

    [Fact]
    public void 区切りの外の閉じはそのまま残す_写真の指定の閉じ() =>
        Assert.Equal("::: screen a\n:::\n", PlatformText.Apply("::: screen a\n:::", TargetPlatform.Windows, "1", "a.md"));

    [Fact]
    public void 名前と表示名()
    {
        Assert.Equal("windows", PlatformText.Name(TargetPlatform.Windows));
        Assert.Equal("mac", PlatformText.Name(TargetPlatform.Mac));
        Assert.Equal("Windows", PlatformText.DisplayName(TargetPlatform.Windows));
        Assert.Equal("Mac", PlatformText.DisplayName(TargetPlatform.Mac));
    }

    [Fact]
    public void nullは例外() => Assert.Throws<ArgumentNullException>(() => PlatformText.Apply(null!, TargetPlatform.Mac, "1", "a"));
}
