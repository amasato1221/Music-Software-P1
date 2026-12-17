using System.Reflection;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.Core.Tests;

/// <summary>機能ツアーの中身（FeatureTour・TourTargets）のテスト。</summary>
public class FeatureTourTests
{
    [Fact]
    public void すべての場所に見出しと説明と目印がある_目印は重ならない()
    {
        Assert.True(FeatureTour.Steps.Count >= 10);
        Assert.All(FeatureTour.Steps, s =>
        {
            Assert.False(string.IsNullOrWhiteSpace(s.Title));
            Assert.False(string.IsNullOrWhiteSpace(s.Text));
            Assert.False(string.IsNullOrWhiteSpace(s.TargetId));
        });
        Assert.Equal(FeatureTour.Steps.Count, FeatureTour.Steps.Select(s => s.TargetId).Distinct().Count());
    }

    [Fact]
    public void 目印はTourTargetsの定数だけを使い_定数はすべて機能ツアーか新機能ツアーか機能を探すで使う()
    {
        string[] constants = typeof(TourTargets).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral)
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToArray();
        // 新機能ツアー（WhatsNewTour）・機能を探す（FeatureSearch、Issue #191）だけで使う目印もある
        string[] used = FeatureTour.Steps.Select(s => s.TargetId!)
            .Concat(WhatsNewTour.Items.Select(i => i.Step.TargetId!))
            .Concat(FeatureSearch.Features.Select(e => e.Location!.TargetId!))
            .Distinct()
            .ToArray();
        Assert.Equal(constants.OrderBy(c => c), used.OrderBy(c => c));
    }

    [Fact]
    public void 最初はメニュー_最後はヘルプで_モードは切り替えない()
    {
        Assert.Null(FeatureTour.Steps[0].ModeId);
        Assert.Equal(TourTargets.Menu, FeatureTour.Steps[0].TargetId);
        TourStep last = FeatureTour.Steps[^1];
        Assert.Null(last.ModeId);
        Assert.Equal(TourTargets.Help, last.TargetId);
    }

    [Fact]
    public void 主なモードを全部回る_モードの目印はそのモードの場所にある()
    {
        string?[] modes = FeatureTour.Steps.Select(s => s.ModeId).Where(m => m is not null).Distinct().ToArray();
        Assert.Equal(
            new[] { ModeIds.Player, ModeIds.Synth, ModeIds.Sequencer, ModeIds.Recorder, "sampler", "audioedit", "browser" },
            modes);

        // モード画面の部品（"player.add" など）は、そのモードへ切り替えた場所で囲む
        Assert.All(
            FeatureTour.Steps.Where(s => !s.TargetId!.StartsWith("app.", StringComparison.Ordinal)),
            s => Assert.StartsWith(s.ModeId + ".", s.TargetId, StringComparison.Ordinal));
    }
}

/// <summary>機能ツアーの進み具合（TourSession）のテスト。</summary>
public class TourSessionTests
{
    private static readonly TourStep[] Three =
    {
        new(null, "a", "1つ目", "説明1"),
        new(ModeIds.Player, "b", "2つ目", "説明2"),
        new(ModeIds.Synth, "c", "3つ目", "説明3"),
    };

    [Fact]
    public void 場所がないと例外()
    {
        Assert.Throws<ArgumentNullException>(() => new TourSession(null!));
        Assert.Throws<ArgumentException>(() => new TourSession(Array.Empty<TourStep>()));
    }

    [Fact]
    public void 最初の場所から始まる_戻れない()
    {
        var session = new TourSession(Three);
        Assert.Equal(0, session.Index);
        Assert.Equal(3, session.Count);
        Assert.Same(Three[0], session.Current);
        Assert.Equal("1 / 3", session.ProgressText);
        Assert.False(session.CanGoBack);
        Assert.False(session.IsLast);
        Assert.False(session.IsFinished);
        Assert.False(session.MoveBack());
        Assert.Equal(0, session.Index);
    }

    [Fact]
    public void 次へで進み_最後の次へで終わる_終わったあとは進まない()
    {
        var session = new TourSession(Three);
        Assert.True(session.MoveNext());
        Assert.Equal("2 / 3", session.ProgressText);
        Assert.True(session.CanGoBack);
        Assert.True(session.MoveNext());
        Assert.True(session.IsLast);
        Assert.Same(Three[2], session.Current);
        Assert.False(session.MoveNext());   // 最後の「終わる」
        Assert.True(session.IsFinished);
        Assert.Equal(2, session.Index);
        Assert.False(session.CanGoBack);    // 終わったら戻れない
        Assert.False(session.MoveBack());
        Assert.False(session.MoveNext());   // 終わったあと
        Assert.Equal(2, session.Index);
    }

    [Fact]
    public void 戻るで前の場所へ()
    {
        var session = new TourSession(Three);
        session.MoveNext();
        session.MoveNext();
        Assert.True(session.MoveBack());
        Assert.Equal(1, session.Index);
        Assert.False(session.IsLast);
    }

    [Fact]
    public void スキップで途中で終わる()
    {
        var session = new TourSession(Three);
        session.MoveNext();
        session.Skip();
        Assert.True(session.IsFinished);
        Assert.Equal(1, session.Index);
        Assert.False(session.CanGoBack);
        Assert.False(session.MoveNext());
    }

    [Fact]
    public void 場所が1つなら最初から最後()
    {
        var session = new TourSession(new[] { Three[0] });
        Assert.True(session.IsLast);
        Assert.Equal("1 / 1", session.ProgressText);
        Assert.False(session.MoveNext());
        Assert.True(session.IsFinished);
    }

    /// <summary>「戻れるか」の複数条件網羅（最初の場所か × 終わったか の4通り）。</summary>
    [Theory]
    [InlineData(0, false, false)]
    [InlineData(0, true, false)]
    [InlineData(1, false, true)]
    [InlineData(1, true, false)]
    public void 戻れるか(int index, bool finished, bool expected)
    {
        var session = new TourSession(Three);
        for (int i = 0; i < index; i++)
        {
            session.MoveNext();
        }

        if (finished)
        {
            session.Skip();
        }

        Assert.Equal(expected, session.CanGoBack);
    }
}

/// <summary>コーチマークの置き場所（CoachMarkLayout・TourRect）のテスト。</summary>
public class CoachMarkLayoutTests
{
    private static readonly TourRect Area = new(0, 0, 1000, 600);

    [Fact]
    public void 四角の右端と下端()
    {
        var r = new TourRect(10, 20, 30, 40);
        Assert.Equal(40, r.Right);
        Assert.Equal(60, r.Bottom);
    }

    [Fact]
    public void 囲みは少し広げる()
    {
        Assert.Equal(new TourRect(96, 46, 208, 108), CoachMarkLayout.Inflate(new TourRect(100, 50, 200, 100), Area));
        Assert.Equal(new TourRect(90, 40, 220, 120), CoachMarkLayout.Inflate(new TourRect(100, 50, 200, 100), Area, 10));
    }

    [Fact]
    public void 広げても画面の外にははみ出さない()
    {
        Assert.Equal(new TourRect(0, 0, 1000, 600), CoachMarkLayout.Inflate(new TourRect(0, 0, 1000, 600), Area));
        Assert.Equal(new TourRect(0, 0, 0, 0), CoachMarkLayout.Inflate(new TourRect(-50, -50, 10, 10), Area));   // 画面の外の部品は大きさ 0
    }

    [Fact]
    public void 囲みがなければ中央_吹き出しが画面より大きければ左上にそろえる()
    {
        Assert.Equal((300d, 200d), CoachMarkLayout.PlaceBubble(Area, null, 400, 200));
        Assert.Equal((0d, 0d), CoachMarkLayout.PlaceBubble(Area, null, 1200, 800));
        Assert.Equal((60d, 70d), CoachMarkLayout.PlaceBubble(new TourRect(10, 20, 500, 300), null, 400, 200));
    }

    [Fact]
    public void 下に入れば下()
    {
        Assert.Equal((100d, 162d), CoachMarkLayout.PlaceBubble(Area, new TourRect(100, 50, 200, 100), 300, 200));
    }

    [Fact]
    public void 下に入らず上に入れば上()
    {
        Assert.Equal((100d, 238d), CoachMarkLayout.PlaceBubble(Area, new TourRect(100, 450, 200, 100), 300, 200));
    }

    [Fact]
    public void どちらにも入らなければ縦は中央()
    {
        Assert.Equal((100d, 200d), CoachMarkLayout.PlaceBubble(Area, new TourRect(100, 100, 200, 400), 300, 200));
    }

    /// <summary>上下の判定の境目（ちょうど入る・1 足りない）。</summary>
    [Theory]
    [InlineData(376, 488)]   // 376+100+12+100 = 588 = 600-12：下にちょうど入る
    [InlineData(377, 265)]   // 下に 1 足りない → 上：377-12-100
    public void 下に入るかの境目(double targetY, double expectedY)
    {
        (double _, double y) = CoachMarkLayout.PlaceBubble(Area, new TourRect(100, targetY, 200, 100), 300, 100);
        Assert.Equal(expectedY, y);
    }

    [Theory]
    [InlineData(112, 250)]   // 112-12-100 = 0 で上の余白 12 が足りない → 中央 (600-100)/2
    [InlineData(124, 12)]    // 124-12-100 = 12：上にちょうど入る
    public void 上に入るかの境目(double targetY, double expectedY)
    {
        (double _, double y) = CoachMarkLayout.PlaceBubble(Area, new TourRect(100, targetY, 200, 470), 300, 100);
        Assert.Equal(expectedY, y);
    }

    [Theory]
    [InlineData(5, 12)]      // 左に寄りすぎ → 端から Gap
    [InlineData(500, 500)]   // そのまま囲みの左端
    [InlineData(900, 688)]   // 右にはみ出す → 1000-12-300
    public void 横は囲みの左端にそろえ_はみ出さないように寄せる(double targetX, double expectedX)
    {
        (double x, double _) = CoachMarkLayout.PlaceBubble(Area, new TourRect(targetX, 50, 50, 50), 300, 100);
        Assert.Equal(expectedX, x);
    }
}
