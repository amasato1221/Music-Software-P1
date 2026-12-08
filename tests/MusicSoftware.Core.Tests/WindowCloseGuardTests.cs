using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>WindowCloseGuard（メイン画面を閉じるときの状態管理）のテスト。</summary>
public class WindowCloseGuardTests
{
    [Fact]
    public void 初めての閉じる要求_止めて確認を始める()
    {
        var guard = new WindowCloseGuard();
        Assert.Equal(CloseRequestAction.CancelAndCheck, guard.OnCloseRequested());
        Assert.False(guard.IsConfirmed);
        Assert.False(guard.ShouldInvokeClose);
    }

    [Fact]
    public void 確認中に重ねて要求_止めるだけで確認は始めない()
    {
        var guard = new WindowCloseGuard();
        guard.OnCloseRequested();
        Assert.Equal(CloseRequestAction.CancelOnly, guard.OnCloseRequested());
    }

    [Fact]
    public void 確認で閉じてよい_確認済みになり次の要求はそのまま閉じる()
    {
        var guard = new WindowCloseGuard();
        guard.OnCloseRequested();
        Assert.True(guard.CompleteCheck(true));
        Assert.True(guard.IsConfirmed);
        Assert.True(guard.ShouldInvokeClose);
        Assert.Equal(CloseRequestAction.Allow, guard.OnCloseRequested());
    }

    [Fact]
    public void 確認で閉じない_未確認に戻り次の要求で確認をやり直す()
    {
        var guard = new WindowCloseGuard();
        guard.OnCloseRequested();
        Assert.False(guard.CompleteCheck(false));
        Assert.False(guard.IsConfirmed);
        Assert.False(guard.ShouldInvokeClose);
        Assert.Equal(CloseRequestAction.CancelAndCheck, guard.OnCloseRequested());
    }

    /// <summary>
    /// ShouldInvokeClose（確認済み かつ まだ閉じていない）の複数条件網羅。全4通り。
    /// </summary>
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    public void Close呼び直しの条件の組み合わせ(bool confirmed, bool closed, bool expected)
    {
        var guard = new WindowCloseGuard();
        guard.OnCloseRequested();
        guard.CompleteCheck(confirmed);
        if (closed)
        {
            guard.MarkClosed();
        }

        Assert.Equal(expected, guard.ShouldInvokeClose);
    }

    [Fact]
    public void 確認がすぐ終わる流れ_Closingの後でだけClose呼び直しが必要になる()
    {
        // 不具合の再現手順（同期的に確認が終わる場合）を状態の動きで確認する
        var guard = new WindowCloseGuard();
        Assert.Equal(CloseRequestAction.CancelAndCheck, guard.OnCloseRequested());
        Assert.True(guard.CompleteCheck(true));
        Assert.True(guard.ShouldInvokeClose);

        // 呼び直した Close() による2回目の Closing は止めない
        Assert.Equal(CloseRequestAction.Allow, guard.OnCloseRequested());
        guard.MarkClosed();
        Assert.False(guard.ShouldInvokeClose);
    }
}
