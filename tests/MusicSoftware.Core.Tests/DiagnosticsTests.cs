using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

public class PrivacyScrubberTests
{
    private readonly PrivacyScrubber _scrubber = new("taro", "TARO-PC");

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("問題なし", "問題なし")]
    public void 空や対象なし_そのまま(string? text, string? expected)
    {
        Assert.Equal(expected, _scrubber.Scrub(text));
    }

    [Theory]
    // 拡張子だけ残す（空白を含む名前、点を含むフォルダ名、UNC パス）
    [InlineData(@"開けません: C:\Users\taro\My Music\好きな曲 1.mp3", @"開けません: …\*.mp3")]
    [InlineData(@"C:\Music.v2\a.flac を読み込み", @"…\*.flac を読み込み")]
    [InlineData(@"\\nas\share\曲.wav", @"…\*.wav")]
    [InlineData(@"at X.Y() in D:\a\src\Player.cs:line 42", @"at X.Y() in …\*.cs:line 42")]
    // 拡張子がないパスは丸ごと伏せる
    [InlineData(@"フォルダ C:\Users\someone\Music がありません", @"フォルダ （パス） がありません")]
    [InlineData(@"保存先 d:\data", @"保存先 （パス）")]
    // 拡張子の後ろに英数字が続くものは拡張子とみなさない（6文字以上も同じ）
    [InlineData(@"C:\x\file.toolongext", @"（パス）")]
    public void パスは拡張子だけ残す(string text, string expected)
    {
        Assert.Equal(expected, _scrubber.Scrub(text));
    }

    [Theory]
    // Mac のパスも拡張子だけ残す（空白・日本語を含む名前、外付けディスク、スタックトレース、~/、file://）
    [InlineData("開けません: /Users/taro/My Music/好きな曲 1.mp3", "開けません: …/*.mp3")]
    [InlineData("/Volumes/USB ドライブ/曲.wav を読み込み", "…/*.wav を読み込み")]
    [InlineData("at X.Y() in /Users/runner/work/src/Player.cs:line 42", "at X.Y() in …/*.cs:line 42")]
    [InlineData("~/Music/a.flac", "…/*.flac")]
    [InlineData("file:///Users/taro/a.m4a", "…/*.m4a")]
    // 点を含むフォルダ名（後ろに / が続くものは拡張子とみなさない）
    [InlineData("/Users/taro/Music.v2/a.flac", "…/*.flac")]
    // 日本語の直後や引用符の中でも伏せる
    [InlineData("ファイル/Users/taro/a.mp3が開けません", "ファイル…/*.mp3が開けません")]
    [InlineData("\"/Users/taro/a.mp3\" を開く", "\"…/*.mp3\" を開く")]
    // 区切りが / の Windows のパスも、場所の部分は伏せる
    [InlineData("C:/Users/taro/a.mp3", "C:…/*.mp3")]
    // Windows と Mac のパスが混ざっていても両方伏せる
    [InlineData(@"C:\Users\taro\a.mp3 と /Users/taro/b.wav", @"…\*.mp3 と …/*.wav")]
    // 拡張子がないパスは丸ごと伏せる
    [InlineData("フォルダ /Users/someone/Music がありません", "フォルダ （パス） がありません")]
    [InlineData("保存先 ~/Music", "保存先 （パス）")]
    [InlineData("~/", "（パス）")]
    [InlineData(@"C:\data /Users/x", "（パス） （パス）")]
    // 6文字以上の拡張子は拡張子とみなさない
    [InlineData("/x/file.toolongext", "（パス）")]
    // 迷う短い語は伏せる側に倒す
    [InlineData("cmd /c", "cmd （パス）")]
    public void Macのパスも拡張子だけ残す(string text, string expected)
    {
        Assert.Equal(expected, _scrubber.Scrub(text));
    }

    [Theory]
    // URL（:// の / は直後が / なので始まりにならず、後ろの / は英字や / の直後）
    [InlineData("https://example.com/a.mp3")]
    // 英数字・記号の直後の / は場所の始まりとみなさない
    [InlineData("A/B テスト")]
    [InlineData("2026/12/11")]
    [InlineData("./x")]
    [InlineData("_/x")]
    [InlineData("~~/x")]
    [InlineData("%/x")]
    [InlineData("-/x")]
    [InlineData("…/x")]
    // / の直後が空白・/・* なら始まりとみなさない
    [InlineData("速度 1.0 / キー")]
    [InlineData("a //b")]
    [InlineData("/*")]
    // 伏せた後の文字はもう一度通しても変わらない
    [InlineData(@"…/*.mp3 と …\*.wav と （パス）")]
    public void Macのパスでないものは伏せない(string text)
    {
        Assert.Equal(text, _scrubber.Scrub(text));
    }

    [Fact]
    public void Macのユーザー名とパスを両方伏せる()
    {
        var scrubber = new PrivacyScrubber("hanako", "Hanakos-MacBook-Air");
        Assert.Equal(
            "（ユーザー） が （PC） で …/*.mp3 を開けない",
            scrubber.Scrub("hanako が Hanakos-MacBook-Air で /Users/hanako/Music/曲.mp3 を開けない"));
    }

    [Fact]
    public void ユーザー名とPC名_大文字小文字を問わず伏せる()
    {
        Assert.Equal("（ユーザー） が （PC） で操作", _scrubber.Scrub("TARO が taro-pc で操作"));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("a", " ")]     // 短すぎる名前は伏せない（普通の文字まで消えるため）
    [InlineData("", "")]
    public void 名前が不明や短い_名前は伏せない(string? user, string? machine)
    {
        var scrubber = new PrivacyScrubber(user, machine);
        Assert.Equal("a b", scrubber.Scrub("a b"));
    }

    [Fact]
    public void 名前の前後の空白は無視して伏せる()
    {
        Assert.Equal("（ユーザー）", new PrivacyScrubber(" hanako ", null).Scrub("hanako"));
    }

    [Fact]
    public void 正規表現の記号を含む名前も文字どおりに伏せる()
    {
        Assert.Equal("（PC） と a.b", new PrivacyScrubber(null, "a+b").Scrub("a+b と a.b"));
    }
}

public class CrashReportPolicyTests
{
    /// <summary>
    /// 判定「同意が true かつ 送り先あり かつ 送信数が上限未満」の複数条件網羅。
    /// 同意は true / false / null（未回答）の3通り、送信数は 上限-1 / 上限 の2通りで、3×2×2 = 12通り。
    /// </summary>
    [Theory]
    [InlineData(true, true, 9, true)]
    [InlineData(true, true, 10, false)]
    [InlineData(true, false, 9, false)]
    [InlineData(true, false, 10, false)]
    [InlineData(false, true, 9, false)]
    [InlineData(false, true, 10, false)]
    [InlineData(false, false, 9, false)]
    [InlineData(false, false, 10, false)]
    [InlineData(null, true, 9, false)]
    [InlineData(null, true, 10, false)]
    [InlineData(null, false, 9, false)]
    [InlineData(null, false, 10, false)]
    public void 送ってよいか_全組み合わせ(bool? consented, bool hasDestination, int sent, bool expected)
    {
        Assert.Equal(expected, CrashReportPolicy.ShouldSend(consented, hasDestination, sent));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void 同意を聞く必要があるか(bool? consented, bool expected)
    {
        Assert.Equal(expected, CrashReportPolicy.NeedsConsent(consented));
    }

    [Theory]
    [InlineData(null, 3, "")]
    [InlineData("", 3, "")]
    [InlineData("a\nb", 3, "a\nb")]                // 行数が上限より少ない
    [InlineData("a\nb\nc", 3, "a\nb\nc")]          // ちょうど上限
    [InlineData("a\r\nb\r\nc\r\nd\r\n", 3, "b\nc\nd")]  // 上限を超える（CRLF と最後の改行）
    public void ログの最後の行(string? text, int max, string expected)
    {
        Assert.Equal(expected, CrashReportPolicy.Tail(text, max));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void 行数が0以下_例外(int max)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CrashReportPolicy.Tail("a", max));
    }

    [Fact]
    public void 既定は50行()
    {
        string text = string.Join('\n', Enumerable.Range(1, 60));
        Assert.Equal(50, CrashReportPolicy.Tail(text).Split('\n').Length);
    }
}

public class ShellCrashReportConsentTests
{
    private readonly MemorySettingsStore _settings = new();

    private ShellViewModel Create(bool? saved)
    {
        _settings.Sections[ModeIds.App] = new AppSettings { SendCrashReports = saved };
        var shell = new ShellViewModel(new[] { new FakeMode("player", 10) }, _settings, new UpdateCoordinator(new FakeUpdateClient()),
            new ImmediateDispatcher(), new RecordingLogger(), "0.3.0");
        shell.Initialize();
        return shell;
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void 同意を聞く必要があるか(bool? saved, bool expected)
    {
        Assert.Equal(expected, Create(saved).NeedsCrashReportConsent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 答えを保存する_変更を通知(bool answer)
    {
        ShellViewModel shell = Create(null);
        var changed = new List<string?>();
        shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        shell.SetCrashReportConsent(answer);
        Assert.Equal(answer, ((AppSettings)_settings.Sections[ModeIds.App]).SendCrashReports);
        Assert.False(shell.NeedsCrashReportConsent);
        Assert.Equal(1, _settings.FlushCount);
        Assert.Contains(nameof(ShellViewModel.NeedsCrashReportConsent), changed);
    }
}

public class NullProblemReporterTests
{
    [Fact]
    public void 何もしない_共有の1つ()
    {
        var report = new ProblemReport("c", "s", new Dictionary<string, string?> { ["k"] = "v" });

        NullProblemReporter.Instance.Report(report);   // 例外を投げない

        Assert.Same(NullProblemReporter.Instance, NullProblemReporter.Instance);
        Assert.Equal(("c", "s", "v"), (report.Category, report.Summary, report.Details["k"]));
    }
}
