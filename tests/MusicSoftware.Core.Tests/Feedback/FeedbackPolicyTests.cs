using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Feedback;

namespace MusicSoftware.Core.Tests.Feedback;

/// <summary>意見の入力チェックと送る内容の組み立て（テスト仕様書 F-01〜）。</summary>
public class FeedbackPolicyTests
{
    private static readonly PrivacyScrubber Scrubber = new("taro", "TARO-PC");

    [Theory]
    [InlineData(FeedbackKind.Bug, "不具合", "bug")]
    [InlineData(FeedbackKind.Request, "要望", "request")]
    [InlineData(FeedbackKind.Other, "その他", "other")]
    public void 種類の表示名とタグ(FeedbackKind kind, string label, string tag)
    {
        Assert.Equal(label, FeedbackPolicy.KindLabel(kind));
        Assert.Equal(tag, FeedbackPolicy.KindTag(kind));
    }

    [Theory]
    // 送った数の上限（境界値：上限-1 は通る、上限ちょうどは止める）
    [InlineData("本文", null, null, FeedbackPolicy.MaxPerSession - 1, FeedbackProblem.None)]
    [InlineData("本文", null, null, FeedbackPolicy.MaxPerSession, FeedbackProblem.TooManyThisSession)]
    // 本文（null・空・空白だけは空扱い）
    [InlineData(null, null, null, 0, FeedbackProblem.EmptyMessage)]
    [InlineData("", null, null, 0, FeedbackProblem.EmptyMessage)]
    [InlineData(" \n ", null, null, 0, FeedbackProblem.EmptyMessage)]
    // 名前（null と空は匿名で可）
    [InlineData("本文", "", null, 0, FeedbackProblem.None)]
    [InlineData("本文", "山田", null, 0, FeedbackProblem.None)]
    // メールアドレス
    [InlineData("本文", null, "a@b.jp", 0, FeedbackProblem.None)]
    [InlineData("本文", null, "abc", 0, FeedbackProblem.InvalidEmail)]
    public void 入力チェック(string? message, string? name, string? email, int sent, FeedbackProblem expected)
    {
        Assert.Equal(expected, FeedbackPolicy.Validate(message, name, email, sent));
    }

    [Fact]
    public void 本文の長さ_前後の空白を除いて上限まで()
    {
        string max = new('あ', FeedbackPolicy.MaxMessageLength);
        Assert.Equal(FeedbackProblem.None, FeedbackPolicy.Validate("  " + max + "  ", null, null, 0));
        Assert.Equal(FeedbackProblem.MessageTooLong, FeedbackPolicy.Validate(max + "い", null, null, 0));
    }

    [Fact]
    public void 名前の長さ_前後の空白を除いて上限まで()
    {
        string max = new('名', FeedbackPolicy.MaxNameLength);
        Assert.Equal(FeedbackProblem.None, FeedbackPolicy.Validate("本文", " " + max + " ", null, 0));
        Assert.Equal(FeedbackProblem.NameTooLong, FeedbackPolicy.Validate("本文", max + "x", null, 0));
    }

    [Fact]
    public void 問題が複数あるときは上限_本文_名前_メールの順に1つ返す()
    {
        string longName = new('x', FeedbackPolicy.MaxNameLength + 1);
        Assert.Equal(FeedbackProblem.TooManyThisSession, FeedbackPolicy.Validate("", longName, "x", FeedbackPolicy.MaxPerSession));
        Assert.Equal(FeedbackProblem.EmptyMessage, FeedbackPolicy.Validate("", longName, "x", 0));
        Assert.Equal(FeedbackProblem.NameTooLong, FeedbackPolicy.Validate("本文", longName, "x", 0));
    }

    [Theory]
    // 空欄は匿名として受け付ける
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("  ", true)]
    // 複数条件網羅（@ が先頭でない／@ が1つ／空白なし／点が先頭でない／点が末尾でない）
    [InlineData("taro@example.com", true)]        // すべて真
    [InlineData(" taro@example.com ", true)]      // 前後の空白は除く
    [InlineData("@example.com", false)]           // @ が先頭
    [InlineData("taro.example.com", false)]       // @ がない
    [InlineData("ta@ro@example.com", false)]      // @ が2つ
    [InlineData("ta ro@example.com", false)]      // 途中に空白
    [InlineData("taro@.com", false)]              // 点がドメインの先頭
    [InlineData("taro@example.", false)]          // 点がドメインの末尾
    [InlineData("taro@example", false)]           // ドメインに点がない
    [InlineData("taro@", false)]                  // ドメインが空
    public void メールアドレスの形(string? email, bool expected)
    {
        Assert.Equal(expected, FeedbackPolicy.IsValidEmail(email));
    }

    [Theory]
    [InlineData(FeedbackProblem.None, "")]
    [InlineData(FeedbackProblem.TooManyThisSession, "5 件まで")]
    [InlineData(FeedbackProblem.EmptyMessage, "入力してください")]
    [InlineData(FeedbackProblem.MessageTooLong, "4000 文字以内")]
    [InlineData(FeedbackProblem.NameTooLong, "100 文字以内")]
    [InlineData(FeedbackProblem.InvalidEmail, "メールアドレス")]
    public void 理由の文(FeedbackProblem problem, string expected)
    {
        string text = FeedbackPolicy.Describe(problem);
        if (expected.Length == 0)
        {
            Assert.Empty(text);
        }
        else
        {
            Assert.Contains(expected, text);
        }
    }

    [Fact]
    public void 組み立て_匿名で添付なし()
    {
        FeedbackRequest r = FeedbackPolicy.Build(FeedbackKind.Request, "  音量を上げたい  ", " ", "", includeLog: false, "ログ", includeScreenshot: false, new byte[] { 1 }, Scrubber);
        Assert.Equal(FeedbackKind.Request, r.Kind);
        Assert.Equal("【要望】音量を上げたい", r.Message);
        Assert.Null(r.Name);
        Assert.Null(r.Email);
        Assert.Null(r.Log);
        Assert.Null(r.Screenshot);
    }

    [Fact]
    public void 組み立て_名前とメールは伏せずに前後の空白だけ除く()
    {
        // 利用者が自分で入れた名前は、Windows のユーザー名と同じでも伏せない
        FeedbackRequest r = FeedbackPolicy.Build(FeedbackKind.Bug, "落ちた", " taro ", " t@a.jp ", false, null, false, null, Scrubber);
        Assert.Equal("taro", r.Name);
        Assert.Equal("t@a.jp", r.Email);
    }

    [Fact]
    public void 組み立て_本文とログの個人情報は伏せ_ログは最後の50行だけ()
    {
        string log = string.Join('\n', Enumerable.Range(1, 60).Select(i => $"{i}行目 taro C:\\Users\\taro\\曲.mp3"));
        FeedbackRequest r = FeedbackPolicy.Build(FeedbackKind.Bug, @"C:\Users\taro\曲.wav が開けない", null, null, true, log, true, new byte[] { 1, 2 }, Scrubber);
        Assert.Equal(@"【不具合】…\*.wav が開けない", r.Message);
        Assert.NotNull(r.Log);
        string[] lines = r.Log!.Split('\n');
        Assert.Equal(CrashReportPolicy.LogTailLines, lines.Length);
        Assert.StartsWith("11行目", lines[0]);
        Assert.DoesNotContain("taro", r.Log);
        Assert.Contains(@"…\*.mp3", r.Log);
        Assert.Equal(new byte[] { 1, 2 }, r.Screenshot);
    }

    [Theory]
    // ログ：添えるか × ログがあるか（判定条件・条件・複数条件網羅）
    [InlineData(true, "記録", true)]
    [InlineData(true, "", false)]
    [InlineData(true, null, false)]
    [InlineData(false, "記録", false)]
    public void 組み立て_ログを添える条件(bool include, string? log, bool attached)
    {
        FeedbackRequest r = FeedbackPolicy.Build(FeedbackKind.Other, "x", null, null, include, log, false, null, Scrubber);
        Assert.Equal(attached, r.Log is not null);
    }

    public static TheoryData<bool, byte[]?, bool> ScreenshotCases => new()
    {
        // 画像：添えるか × 画像があるか（null・空・あり）
        { true, new byte[] { 9 }, true },
        { true, Array.Empty<byte>(), false },
        { true, null, false },
        { false, new byte[] { 9 }, false },
    };

    [Theory]
    [MemberData(nameof(ScreenshotCases))]
    public void 組み立て_画像を添える条件(bool include, byte[]? image, bool attached)
    {
        FeedbackRequest r = FeedbackPolicy.Build(FeedbackKind.Other, "x", null, null, false, null, include, image, Scrubber);
        Assert.Equal(attached, r.Screenshot is not null);
    }

    [Fact]
    public void 組み立て_引数がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => FeedbackPolicy.Build(FeedbackKind.Bug, null!, null, null, false, null, false, null, Scrubber));
        Assert.Throws<ArgumentNullException>(() => FeedbackPolicy.Build(FeedbackKind.Bug, "x", null, null, false, null, false, null, null!));
    }

    [Fact]
    public void 送った数を数える()
    {
        var session = new FeedbackSession();
        Assert.Equal(0, session.SentCount);
        session.MarkSent();
        session.MarkSent();
        Assert.Equal(2, session.SentCount);
    }
}
