using MusicSoftware.AudioEdit.Pages;
using MusicSoftware.Core.Editing;

namespace MusicSoftware.AudioEdit.Tests.Pages;

/// <summary>PageUndoRecorder（ページの操作を履歴に積む手伝い、Issue #171）のテスト。</summary>
public sealed class PageUndoRecorderTests
{
    private int _value;
    private readonly List<int> _restored = new();

    private PageUndoRecorder<int> Create(UndoHistory? history = null) =>
        new(() => _value, v => { _restored.Add(v); _value = v; }) { History = history };

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => new PageUndoRecorder<int>(null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new PageUndoRecorder<int>(() => 0, null!));
    }

    [Fact]
    public void 変わったら積み_元に戻すと前の値になる()
    {
        var history = new UndoHistory();
        PageUndoRecorder<int> r = Create(history);
        Assert.Same(history, r.History);
        Assert.Equal(0, r.Committed);

        _value = 5;
        Assert.True(r.Record("変更"));
        Assert.Equal(5, r.Committed);
        Assert.Equal("変更", history.UndoName);

        Assert.True(history.Undo());
        Assert.Equal(0, _value);
        Assert.Equal(0, r.Committed);
        Assert.True(history.Redo());
        Assert.Equal(5, _value);
        Assert.Equal(new[] { 0, 5 }, _restored);
    }

    [Fact]
    public void 変わっていなければ積まない()
    {
        var history = new UndoHistory();
        PageUndoRecorder<int> r = Create(history);
        Assert.False(r.Record("変更"));
        Assert.False(history.CanUndo);
    }

    [Fact]
    public void 履歴がなければ積まないが基準は進む()
    {
        PageUndoRecorder<int> r = Create();
        _value = 3;
        Assert.False(r.Record("変更"));
        Assert.Equal(3, r.Committed);
    }

    [Fact]
    public void 基準を今の状態にする()
    {
        var history = new UndoHistory();
        PageUndoRecorder<int> r = Create(history);
        _value = 7;
        r.Reset();
        Assert.Equal(7, r.Committed);
        Assert.False(r.Record("変更"));
    }

    [Fact]
    public void 同じ単位の変更は1手にまとめる()
    {
        var history = new UndoHistory();
        PageUndoRecorder<int> r = Create(history);
        _value = 1;
        r.Record("値", "k");
        _value = 2;
        r.Record("値", "k");
        Assert.Single(history.UndoNames);
        history.Undo();
        Assert.Equal(0, _value);
    }

    [Fact]
    public void ドラッグの間は積まず_離したときに1手()
    {
        var history = new UndoHistory();
        PageUndoRecorder<int> r = Create(history);
        r.BeginGesture();
        r.BeginGesture();   // 入れ子
        _value = 1;
        Assert.False(r.Record("途中"));
        _value = 2;
        Assert.False(r.EndGesture("内側"));   // 内側の終わりではまだ積まない
        Assert.False(history.CanUndo);
        Assert.True(r.EndGesture("ドラッグ"));
        Assert.Equal(new[] { "ドラッグ" }, history.UndoNames);

        // 次の操作とはまとめない
        _value = 3;
        r.Record("次", "k");
        Assert.Equal(2, history.UndoNames.Count);
    }

    [Fact]
    public void 始めていないドラッグの終わりは何もしない()
    {
        var history = new UndoHistory();
        PageUndoRecorder<int> r = Create(history);
        _value = 1;
        Assert.False(r.EndGesture("ドラッグ"));
        Assert.False(history.CanUndo);
    }

    [Fact]
    public void ドラッグで変わらなければ積まない()
    {
        var history = new UndoHistory();
        PageUndoRecorder<int> r = Create(history);
        r.BeginGesture();
        Assert.False(r.EndGesture("ドラッグ"));
        Assert.False(history.CanUndo);
    }

    [Fact]
    public void 履歴なしでドラッグを終える()
    {
        PageUndoRecorder<int> r = Create();
        r.BeginGesture();
        _value = 4;
        Assert.False(r.EndGesture("ドラッグ"));
        Assert.Equal(4, r.Committed);
    }

    [Fact]
    public void まとめ中は積まない_二重のDisposeは1回分()
    {
        var history = new UndoHistory();
        PageUndoRecorder<int> r = Create(history);
        IDisposable outer = r.Suspend();
        IDisposable inner = r.Suspend();
        _value = 1;
        Assert.False(r.Record("途中"));
        inner.Dispose();
        inner.Dispose();   // 2回目は数えない
        Assert.False(r.Record("途中"));   // まだ外側が残っている
        outer.Dispose();
        Assert.True(r.Record("まとめ"));
        Assert.Single(history.UndoNames);
    }

    [Fact]
    public void 元に戻す最中は積まない()
    {
        var history = new UndoHistory();
        PageUndoRecorder<int>? r = null;
        bool recordedDuringUndo = true;
        r = new PageUndoRecorder<int>(() => _value, v =>
        {
            _value = v;
            recordedDuringUndo = r!.Record("戻す最中");
        }) { History = history };
        _value = 1;
        r.Record("変更");
        history.Undo();
        Assert.False(recordedDuringUndo);
        Assert.Equal(0, r.Committed);
        Assert.False(history.CanUndo);
    }
}
