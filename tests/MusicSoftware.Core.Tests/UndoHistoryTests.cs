using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Tests.Fakes;

namespace MusicSoftware.Core.Tests;

/// <summary>UndoHistory と共通の操作（U-UH-xx、U-EC-xx）のテスト。</summary>
public class UndoHistoryTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero));

    private UndoHistory Create(int limit = UndoHistory.DefaultLimit) => new(limit, _time);

    /// <summary>呼ばれた順を記録する操作。</summary>
    private sealed class LogCommand(string name, List<string> log) : IEditCommand
    {
        public string Name => name;

        public void Execute() => log.Add("do:" + name);

        public void Undo() => log.Add("undo:" + name);
    }

    /// <summary>元に戻す・やり直しで、履歴へ操作を積もうとする操作（setter から積まれる場合の再現）。</summary>
    private sealed class ReentrantCommand(UndoHistory history) : IEditCommand
    {
        public string Name => "再入";

        public bool Recorded { get; private set; } = true;

        public void Execute() => Recorded = history.Record(new DelegateEditCommand("中", () => { }, () => { }));

        public void Undo() => Recorded = history.Record(new DelegateEditCommand("中", () => { }, () => { }));
    }

    // ───── 作成 ─────

    [Fact]
    public void U_UH_01_作成_上限は1以上_既定は200と1秒()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new UndoHistory(0));
        var h = new UndoHistory();
        Assert.Equal(200, h.Limit);
        Assert.Equal(TimeSpan.FromSeconds(1), h.MergeWindow);
        Assert.Equal(1, new UndoHistory(1).Limit);
        Assert.False(h.CanUndo);
        Assert.False(h.CanRedo);
        Assert.Null(h.UndoName);
        Assert.Null(h.RedoName);
        Assert.Empty(h.UndoNames);
        Assert.Empty(h.RedoNames);
        Assert.False(h.IsDirty);
        Assert.False(h.IsApplying);
        Assert.False(h.IsGrouping);
        h.Clear(); // 通知先がなくても落ちない
        Assert.False(h.CanUndo);
    }

    [Fact]
    public void U_UH_02_nullは例外()
    {
        UndoHistory h = Create();
        Assert.Throws<ArgumentNullException>(() => h.Execute(null!));
        Assert.Throws<ArgumentNullException>(() => h.Record(null!));
        Assert.Throws<ArgumentNullException>(() => h.BeginGroup(null!));
    }

    // ───── 実行・元に戻す・やり直し ─────

    [Fact]
    public void U_UH_03_実行_元に戻す_やり直す_名前と順番()
    {
        UndoHistory h = Create();
        var log = new List<string>();
        int changed = 0, applied = 0;
        h.Changed += (_, _) => changed++;
        h.Applied += (_, _) => applied++;
        h.Execute(new LogCommand("A", log));
        _time.Advance(TimeSpan.FromSeconds(5));
        h.Execute(new LogCommand("B", log));
        Assert.Equal(new[] { "B", "A" }, h.UndoNames);
        Assert.Equal("B", h.UndoName);
        Assert.Equal(2, changed);
        Assert.Equal(0, applied);

        Assert.True(h.Undo());
        Assert.Equal("A", h.UndoName);
        Assert.Equal("B", h.RedoName);
        Assert.True(h.Undo());
        Assert.False(h.Undo());
        Assert.Equal(new[] { "A", "B" }, h.RedoNames);
        Assert.True(h.Redo());
        Assert.True(h.Redo());
        Assert.False(h.Redo());
        Assert.Equal(new[] { "do:A", "do:B", "undo:B", "undo:A", "do:A", "do:B" }, log);
        Assert.Equal(6, changed);
        Assert.Equal(4, applied);
    }

    [Fact]
    public void U_UH_04_新しい操作を積むとやり直しは消える()
    {
        UndoHistory h = Create();
        var log = new List<string>();
        h.Execute(new LogCommand("A", log));
        h.Undo();
        Assert.True(h.CanRedo);
        h.Record(new LogCommand("B", log));
        Assert.False(h.CanRedo);
        Assert.Equal(new[] { "B" }, h.UndoNames);
    }

    [Fact]
    public void U_UH_05_複数まとめて戻す_やり直す_足りなければある分だけ()
    {
        UndoHistory h = Create();
        var log = new List<string>();
        h.Record(new LogCommand("A", log));
        h.Record(new LogCommand("B", log));
        h.Record(new LogCommand("C", log));
        Assert.Equal(2, h.Undo(2));
        Assert.Equal("A", h.UndoName);
        Assert.Equal(1, h.Undo(5));
        Assert.Equal(0, h.Undo(1));
        Assert.Equal(0, h.Undo(0));
        Assert.Equal(3, h.Redo(3));
        Assert.Equal(0, h.Redo(1));
        Assert.Equal(new[] { "undo:C", "undo:B", "undo:A", "do:A", "do:B", "do:C" }, log);
    }

    [Fact]
    public void U_UH_06_元に戻す最中に積まれた操作は無視する()
    {
        UndoHistory h = Create();
        var command = new ReentrantCommand(h);
        h.Record(command);
        h.Undo();
        Assert.False(command.Recorded);
        Assert.False(h.IsApplying);
        Assert.Equal(new[] { "再入" }, h.RedoNames);
        h.Redo();
        Assert.False(command.Recorded);
        Assert.Equal(new[] { "再入" }, h.UndoNames);
    }

    [Fact]
    public void U_UH_07_元に戻す処理が失敗したら履歴は変えず_最中の印も外す()
    {
        UndoHistory h = Create();
        h.Record(new DelegateEditCommand("失敗", () => throw new InvalidOperationException(), () => throw new InvalidOperationException()));
        Assert.Throws<InvalidOperationException>(() => h.Undo());
        Assert.False(h.IsApplying);
        Assert.Equal("失敗", h.UndoName);
        h.Record(new DelegateEditCommand("x", () => { }, () => { }));
        h.Undo();
        Assert.Throws<InvalidOperationException>(() => h.Undo());
        Assert.Equal("失敗", h.UndoName);
        Assert.Equal("x", h.RedoName);
    }

    // ───── 上限と保存した時点 ─────

    [Fact]
    public void U_UH_08_上限を超えたら古いものから捨てる_200段階()
    {
        UndoHistory h = Create();
        var log = new List<string>();
        for (int i = 1; i <= 201; i++)
        {
            h.Record(new LogCommand(i.ToString(System.Globalization.CultureInfo.InvariantCulture), log));
        }

        Assert.Equal(200, h.UndoNames.Count);
        Assert.Equal("2", h.UndoNames[^1]);
        Assert.Equal(200, h.Undo(1000));
        Assert.True(h.IsDirty); // 何もない状態（保存した時点）には戻れない
    }

    [Fact]
    public void U_UH_09_保存した時点_戻すと変更あり_また戻すと変更なし()
    {
        UndoHistory h = Create();
        var log = new List<string>();
        h.Record(new LogCommand("A", log));
        Assert.True(h.IsDirty);
        h.MarkSaved();
        Assert.False(h.IsDirty);
        h.Undo();
        Assert.True(h.IsDirty);
        h.Redo();
        Assert.False(h.IsDirty);
    }

    [Fact]
    public void U_UH_10_保存した時点の操作が上限で捨てられても_いちばん下まで戻せば保存した時点()
    {
        UndoHistory h = Create(limit: 2);
        var log = new List<string>();
        h.Record(new LogCommand("A", log));
        h.MarkSaved();
        h.Record(new LogCommand("B", log));
        h.Record(new LogCommand("C", log)); // A を捨てる
        Assert.Equal(new[] { "C", "B" }, h.UndoNames);
        h.Undo();
        Assert.True(h.IsDirty);
        h.Undo(); // いちばん下 = A の直後 = 保存した時点
        Assert.False(h.IsDirty);
    }

    [Fact]
    public void U_UH_11_保存した時点と別の操作が捨てられても保存した時点は残る()
    {
        UndoHistory h = Create(limit: 2);
        var log = new List<string>();
        h.Record(new LogCommand("A", log));
        h.Record(new LogCommand("B", log));
        h.MarkSaved();
        h.Record(new LogCommand("C", log)); // A を捨てる（保存した時点は B）
        h.Undo();
        Assert.False(h.IsDirty);
    }

    [Fact]
    public void U_UH_12_すべて消すと元に戻せず保存した時点もリセット()
    {
        UndoHistory h = Create(limit: 1);
        var log = new List<string>();
        h.Record(new LogCommand("A", log));
        h.Record(new LogCommand("B", log));
        Assert.True(h.IsDirty);
        int changed = 0;
        h.Changed += (_, _) => changed++;
        h.Clear();
        Assert.Equal(1, changed);
        Assert.False(h.CanUndo);
        Assert.False(h.CanRedo);
        Assert.False(h.IsDirty);
    }

    // ───── まとめる（つまみのドラッグ） ─────

    [Fact]
    public void U_UH_13_同じ値の変更が間隔内に続けば1つにまとまる()
    {
        UndoHistory h = Create();
        double value = 0;
        Assert.True(h.RecordChange("音量", 0.0, 0.1, v => value = v, "vol"));
        _time.Advance(TimeSpan.FromMilliseconds(500));
        Assert.True(h.RecordChange("音量", 0.1, 0.2, v => value = v, "vol"));
        _time.Advance(TimeSpan.FromSeconds(1)); // ちょうど間隔までならまとめる
        Assert.True(h.RecordChange("音量", 0.2, 0.3, v => value = v, "vol"));
        Assert.Equal(new[] { "音量" }, h.UndoNames);
        h.Undo();
        Assert.Equal(0.0, value);
        h.Redo();
        Assert.Equal(0.3, value);
    }

    [Fact]
    public void U_UH_14_まとめない条件_間隔を過ぎた_キーが違う_キーなし_同じ値()
    {
        UndoHistory h = Create();
        double value = 0;
        h.RecordChange("音量", 0.0, 0.1, v => value = v, "vol");
        _time.Advance(TimeSpan.FromMilliseconds(1001));
        h.RecordChange("音量", 0.1, 0.2, v => value = v, "vol"); // 間隔を過ぎた
        h.RecordChange("パン", 0.5, 0.6, v => value = v, "pan"); // キーが違う
        h.RecordChange("音量", 0.2, 0.3, v => value = v); // キーなし
        h.RecordChange("音量", 0.3, 0.4, v => value = v); // キーなし同士もまとめない
        Assert.False(h.RecordChange("音量", 0.4, 0.4, v => value = v, "vol")); // 同じ値は積まない
        Assert.Equal(5, h.UndoNames.Count);
    }

    [Fact]
    public void U_UH_15_まとめない条件_型が違う_まとめられない操作の後()
    {
        UndoHistory h = Create();
        h.RecordChange("a", 1, 2, _ => { }, "k");
        h.RecordChange("a", 1.0, 2.0, _ => { }, "k"); // 型が違う
        h.Record(new DelegateEditCommand("b", () => { }, () => { }));
        h.RecordChange("a", 2.0, 3.0, _ => { }, "k"); // 一番上がまとめられない操作
        Assert.Equal(4, h.UndoNames.Count);
    }

    [Fact]
    public void U_UH_16_まとめない条件_元に戻した後_保存した後_区切った後_間隔0()
    {
        UndoHistory h = Create();
        h.RecordChange("a", 0, 1, _ => { }, "k");
        h.RecordChange("a", 1, 2, _ => { }, "k");
        h.Undo();
        h.Redo();
        h.RecordChange("a", 2, 3, _ => { }, "k"); // 元に戻した後
        Assert.Equal(2, h.UndoNames.Count);

        h.MarkSaved();
        h.RecordChange("a", 3, 4, _ => { }, "k"); // 保存した後
        Assert.Equal(3, h.UndoNames.Count);
        Assert.True(h.IsDirty);

        h.BreakMerge();
        h.RecordChange("a", 4, 5, _ => { }, "k"); // 区切った後
        Assert.Equal(4, h.UndoNames.Count);

        h.MergeWindow = TimeSpan.Zero;
        _time.Advance(TimeSpan.FromTicks(1));
        h.RecordChange("a", 5, 6, _ => { }, "k"); // 間隔0
        Assert.Equal(5, h.UndoNames.Count);
    }

    [Fact]
    public void U_UH_17_保存した時点の操作にはまとめない()
    {
        UndoHistory h = Create();
        h.RecordChange("a", 0, 1, _ => { }, "k");
        h.MarkSaved();

        // MarkSaved で区切られるが、区切りがなくても保存した時点の操作にはまとめないことを確かめる
        h.RecordChange("a", 1, 2, _ => { }, "k");
        h.Undo();
        h.Redo();
        Assert.True(h.IsDirty);
        h.Undo();
        Assert.False(h.IsDirty);
    }

    // ───── まとめて1つの操作にする（グループ） ─────

    [Fact]
    public void U_UH_18_グループ内の操作は1つになり_逆順に戻る()
    {
        UndoHistory h = Create();
        var log = new List<string>();
        using (h.BeginGroup("まとめ"))
        {
            Assert.True(h.IsGrouping);
            h.Execute(new LogCommand("A", log));
            using (h.BeginGroup("内側"))
            {
                h.Execute(new LogCommand("B", log));
            }

            Assert.True(h.IsGrouping);
            Assert.False(h.CanUndo);
            Assert.False(h.Undo()); // まとめている最中は戻せない
        }

        Assert.False(h.IsGrouping);
        Assert.Equal(new[] { "まとめ" }, h.UndoNames);
        h.Undo();
        Assert.Equal(new[] { "do:A", "do:B", "undo:B", "undo:A" }, log);
    }

    [Fact]
    public void U_UH_19_空のグループは履歴を変えず_二重のDisposeは無視()
    {
        UndoHistory h = Create();
        IDisposable g = h.BeginGroup("空");
        g.Dispose();
        g.Dispose();
        Assert.False(h.CanUndo);
        Assert.False(h.IsGrouping);
    }

    [Fact]
    public void U_UH_20_グループの最中はやり直せず_終わるとやり直しは消える()
    {
        UndoHistory h = Create();
        var log = new List<string>();
        h.Record(new LogCommand("A", log));
        h.Undo();
        using (h.BeginGroup("g"))
        {
            Assert.False(h.Redo());
            h.Record(new LogCommand("B", log));
        }

        Assert.False(h.CanRedo);
    }

    [Fact]
    public void U_UH_21_グループ内の記録_まとめ_グループの終わり_すべて消すで変化を通知する()
    {
        UndoHistory h = Create();
        int changed = 0;
        h.Changed += (_, _) => changed++;
        h.RecordChange("a", 0, 1, _ => { }, "k");
        h.RecordChange("a", 1, 2, _ => { }, "k"); // まとめ
        Assert.Equal(2, changed);
        using (h.BeginGroup("g"))
        {
            h.Record(new DelegateEditCommand("x", () => { }, () => { })); // グループ内の記録
            Assert.Equal(3, changed);
        }

        Assert.Equal(4, changed); // グループの終わり
        h.Clear();
        Assert.Equal(5, changed);
    }

    // ───── 共通の操作 ─────

    [Fact]
    public void U_EC_01_値の変更_前後の値と反映()
    {
        int value = 0;
        var c = new ValueChangeCommand<int>("n", v => value = v, 1, 2, "k");
        Assert.Equal("n", c.Name);
        Assert.Equal(1, c.Before);
        Assert.Equal(2, c.After);
        Assert.Equal("k", c.MergeKey);
        c.Execute();
        Assert.Equal(2, value);
        c.Undo();
        Assert.Equal(1, value);
        Assert.Throws<ArgumentNullException>(() => new ValueChangeCommand<int>(null!, _ => { }, 0, 1));
        Assert.Throws<ArgumentNullException>(() => new ValueChangeCommand<int>("n", null!, 0, 1));
    }

    [Fact]
    public void U_EC_02_値の変更_まとめる条件()
    {
        var c = new ValueChangeCommand<int>("n", _ => { }, 1, 2, "k");
        Assert.True(c.TryMerge(new ValueChangeCommand<int>("n", _ => { }, 2, 3, "k")));
        Assert.Equal(1, c.Before);
        Assert.Equal(3, c.After);
        Assert.False(c.TryMerge(new ValueChangeCommand<int>("n", _ => { }, 3, 4, "x"))); // キーが違う
        Assert.False(c.TryMerge(new ValueChangeCommand<long>("n", _ => { }, 3, 4, "k"))); // 型が違う
        Assert.False(c.TryMerge(new DelegateEditCommand("n", () => { }, () => { }))); // 値の変更でない
        var noKey = new ValueChangeCommand<int>("n", _ => { }, 1, 2);
        Assert.False(noKey.TryMerge(new ValueChangeCommand<int>("n", _ => { }, 2, 3))); // キーなし
        Assert.Equal(3, c.After);
    }

    [Fact]
    public void U_EC_03_関数で渡す操作()
    {
        var log = new List<string>();
        var c = new DelegateEditCommand("d", () => log.Add("do"), () => log.Add("undo"));
        Assert.Equal("d", c.Name);
        c.Execute();
        c.Undo();
        Assert.Equal(new[] { "do", "undo" }, log);
        Assert.Throws<ArgumentNullException>(() => new DelegateEditCommand(null!, () => { }, () => { }));
        Assert.Throws<ArgumentNullException>(() => new DelegateEditCommand("d", null!, () => { }));
        Assert.Throws<ArgumentNullException>(() => new DelegateEditCommand("d", () => { }, null!));
    }

    [Fact]
    public void U_EC_04_複数の操作のまとめ()
    {
        var log = new List<string>();
        var c = new CompositeEditCommand("c", new IEditCommand[] { new LogCommand("A", log), new LogCommand("B", log) });
        Assert.Equal("c", c.Name);
        Assert.Equal(2, c.Commands.Count);
        c.Execute();
        c.Undo();
        Assert.Equal(new[] { "do:A", "do:B", "undo:B", "undo:A" }, log);
        Assert.Throws<ArgumentNullException>(() => new CompositeEditCommand(null!, Array.Empty<IEditCommand>()));
        Assert.Throws<ArgumentNullException>(() => new CompositeEditCommand("c", null!));
    }
}
