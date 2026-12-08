using System.Net;
using MusicSoftware.Core.PhoneImport;
using MusicSoftware.Core.Settings;

namespace MusicSoftware.Core.Tests.PhoneImport;

public class PairingKeyTests
{
    [Fact]
    public void 作成_32文字の小文字16進_毎回違う()
    {
        string a = PairingKey.Generate();
        string b = PairingKey.Generate();
        Assert.True(PairingKey.IsValid(a));
        Assert.Equal(PairingKey.Length, a.Length);
        Assert.NotEqual(a, b);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("0123456789abcdef0123456789abcde", false)] // 31文字
    [InlineData("0123456789abcdef0123456789abcdef0", false)] // 33文字
    [InlineData("0123456789ABCDEF0123456789abcdef", false)] // 大文字
    [InlineData("0123456789abcdeg0123456789abcdef", false)] // 16進以外
    [InlineData("0123456789abcdef0123456789abcde/", false)] // '0' より前の文字
    [InlineData("0123456789abcdef0123456789abcde:", false)] // '9' と 'a' の間の文字
    [InlineData("0123456789abcdef0123456789abcdef", true)]
    public void 形の判定(string? key, bool expected) => Assert.Equal(expected, PairingKey.IsValid(key));

    [Theory]
    [InlineData("abc", "abc", true)]
    [InlineData("abc", "abd", false)]
    [InlineData("abc", "abcd", false)]
    [InlineData("abc", null, false)]
    public void 照合(string expected, string? actual, bool result) => Assert.Equal(result, PairingKey.Matches(expected, actual));

    [Fact]
    public void 照合_正解がnull_例外() => Assert.Throws<ArgumentNullException>(() => PairingKey.Matches(null!, "a"));
}

public class LanAddressTests
{
    [Theory]
    [InlineData("10.0.0.1", true)]
    [InlineData("172.15.0.1", false)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.255.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("173.16.0.1", false)]
    [InlineData("192.168.1.10", true)]
    [InlineData("192.169.1.10", false)]
    [InlineData("193.168.1.10", false)]
    [InlineData("169.254.1.1", true)]
    [InlineData("169.253.1.1", false)]
    [InlineData("127.0.0.1", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("::1", true)]
    [InlineData("::ffff:192.168.0.5", true)]
    [InlineData("::ffff:8.8.8.8", false)]
    [InlineData("fe80::1", true)]
    [InlineData("febf::1", true)]
    [InlineData("fec0::1", false)]
    [InlineData("fe00::1", false)]
    [InlineData("fc00::1", true)]
    [InlineData("fd12:3456::1", true)]
    [InlineData("2001:db8::1", false)]
    public void 家庭内のアドレスか(string address, bool expected) => Assert.Equal(expected, LanAddress.IsLocal(IPAddress.Parse(address)));

    [Fact]
    public void null_例外() => Assert.Throws<ArgumentNullException>(() => LanAddress.IsLocal(null!));

    [Theory]
    [InlineData("192.168.1.2", "10.0.0.2,172.16.0.2,192.168.1.2")]
    [InlineData("10.0.0.2", "172.16.0.2,10.0.0.2")]
    [InlineData("172.16.0.2", "172.16.0.2,169.254.3.3")]
    [InlineData(null, "169.254.3.3,127.0.0.1,8.8.8.8,fe80::1")]
    [InlineData(null, "")]
    public void 一番届きやすいアドレスを選ぶ(string? expected, string list)
    {
        var addresses = list.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(IPAddress.Parse);
        Assert.Equal(expected, LanAddress.PickBest(addresses)?.ToString());
    }

    [Fact]
    public void 選ぶ_null_例外() => Assert.Throws<ArgumentNullException>(() => LanAddress.PickBest(null!));
}

public class UploadFileNameTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("noext", "")]
    [InlineData(".m4a", "")]
    [InlineData("a.", "")]
    [InlineData("録音.M4A", ".m4a")]
    [InlineData("dir/sub/a.wav", ".wav")]
    [InlineData("C:\\x\\b.Mp3", ".mp3")]
    public void 拡張子(string? name, string expected) => Assert.Equal(expected, UploadFileName.GetExtension(name));

    [Theory]
    [InlineData("a.m4a", true, true)]
    [InlineData("a.aac", true, true)]
    [InlineData("a.wav", true, false)]
    [InlineData("a.mp3", true, false)]
    [InlineData("a.exe", false, false)]
    [InlineData(null, false, false)]
    public void 受け付けと変換の判定(string? name, bool allowed, bool convert)
    {
        Assert.Equal(allowed, UploadFileName.IsAllowed(name));
        Assert.Equal(convert, UploadFileName.NeedsConversion(name));
    }

    [Theory]
    [InlineData("新規録音 3.m4a", "新規録音 3")]
    [InlineData("../../etc/passwd.wav", "passwd")]
    [InlineData("a<b>c:d.wav", "a_b_c_d")]
    [InlineData("tab\there.wav", "tab_here")]
    [InlineData("  .name. .wav", "name")]
    [InlineData("???.wav", UploadFileName.DefaultBaseName)]
    [InlineData(".wav", "wav")] // 拡張子だけに見える名前は名前として扱い、前のドットを取る
    [InlineData("", UploadFileName.DefaultBaseName)]
    [InlineData(null, UploadFileName.DefaultBaseName)]
    [InlineData(" . .m4a", UploadFileName.DefaultBaseName)]
    public void 安全な名前(string? name, string expected)
    {
        Assert.Equal(expected, UploadFileName.ToSafeBaseName(name));
    }

    [Fact]
    public void 安全な名前_長すぎる_切って末尾の空白も取る()
    {
        string name = new string('あ', UploadFileName.MaxBaseNameLength - 1) + " " + new string('い', 10) + ".m4a";
        string safe = UploadFileName.ToSafeBaseName(name);
        Assert.Equal(new string('あ', UploadFileName.MaxBaseNameLength - 1), safe);
        Assert.Equal(UploadFileName.MaxBaseNameLength, UploadFileName.ToSafeBaseName(new string('x', 200) + ".wav").Length);
    }
}

public class PhoneImportDestinationTests
{
    [Fact]
    public void 選択肢_3つ_表示名()
    {
        Assert.Equal(3, PhoneImportDestinationChoice.All.Count);
        Assert.Equal("録音・エフェクト（録音一覧）", PhoneImportDestinationChoice.Find(PhoneImportDestination.Recorder).ToString());
        Assert.Equal(PhoneImportDestination.Player, PhoneImportDestinationChoice.Find(PhoneImportDestination.Player).Value);
        Assert.Equal(PhoneImportDestination.Sampler, PhoneImportDestinationChoice.Find(PhoneImportDestination.Sampler).Value);
    }

    [Fact]
    public void 定義にない値_既定の録音() =>
        Assert.Equal(PhoneImportDestination.Recorder, PhoneImportDestinationChoice.Find((PhoneImportDestination)99).Value);

    [Fact]
    public void アプリ設定の既定値()
    {
        var s = new AppSettings();
        Assert.Equal(PhoneImportDestination.Recorder, s.PhoneImportDestination);
        Assert.False(s.PhoneImportAlwaysOn);
        Assert.Null(s.PhoneImportKey);
    }

    [Fact]
    public void 決まった値()
    {
        Assert.Equal(48321, PhoneImportLimits.Port);
        Assert.Equal(500L * 1024 * 1024, PhoneImportLimits.MaxFileBytes);
        Assert.Equal(TimeSpan.FromMinutes(10), PhoneImportLimits.SessionLength);
    }
}

public class UploadPageTests
{
    [Fact]
    public void 受け取りページ_URLを埋め込み_HTMLとして無害化()
    {
        string html = UploadPage.Render("/upload?k=abc", "http://pc.local:48321/upload?k=<x>");
        Assert.Contains("const uploadUrl = \"/upload?k=abc\"", html);
        Assert.Contains("value=\"http://pc.local:48321/upload?k=&lt;x&gt;\"", html);
        Assert.Contains("録音ファイルを選んで送る", html);
        Assert.DoesNotContain("{{", html);
    }

    [Fact]
    public void 受け取りページ_null_例外()
    {
        Assert.Throws<ArgumentNullException>(() => UploadPage.Render(null!, "a"));
        Assert.Throws<ArgumentNullException>(() => UploadPage.Render("a", null!));
    }

    [Fact]
    public void 合言葉違いのページ() => Assert.Contains("QR コードを読み直してください", UploadPage.RenderInvalidKey());

    [Fact]
    public void ショートカットの手順_空の行がない()
    {
        Assert.Equal(7, ShortcutGuide.Steps.Count);
        Assert.All(ShortcutGuide.Steps.Concat(ShortcutGuide.Usage).Concat(ShortcutGuide.Troubleshooting), s => Assert.False(string.IsNullOrWhiteSpace(s)));
        Assert.Contains(ShortcutGuide.ShortcutName, ShortcutGuide.Usage[1]);
    }
}
