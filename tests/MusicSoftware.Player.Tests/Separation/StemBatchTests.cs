using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>複数の曲をまとめて順に分離する（Issue #174 の改善案4）のテスト。</summary>
public class StemBatchTests
{
    private static readonly string Save = SeparationFixture.SaveFolder;
    private static readonly string A = Path.Combine(SeparationFixture.Root, "A.mp3");
    private static readonly string B = Path.Combine(SeparationFixture.Root, "B.mp3");
    private static readonly string C = Path.Combine(SeparationFixture.Root, "C.mp3");

    private static SeparationFixture Ready(params string[] songs)
    {
        var f = new SeparationFixture();
        f.InstallModel();
        foreach (string song in songs)
        {
            f.AddSong(song, 300);
            f.Stamps[song] = new FileStamp(song.Length, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        }

        return f;
    }

    // ───────────── 曲の選び方 ─────────────

    [Fact]
    public void 複数の曲を選ぶと1曲目と続く曲になる()
    {
        using var vm = Ready().CreateViewModel();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.SetSources([A, " ", B, "", C]);

        Assert.Equal(A, vm.SourcePath);
        Assert.Equal(new[] { B, C }, vm.QueuedPaths);
        Assert.Equal(3, vm.SourceCount);
        Assert.Equal("A.mp3 ほか 2 曲", vm.SourceName);
        Assert.Contains(nameof(vm.QueuedPaths), changed);

        changed.Clear();
        vm.SetSources([A, B, C]);   // 同じなら知らせない
        Assert.Empty(changed);

        vm.SetSources([A]);          // 1曲目が同じでも続く曲が変われば知らせる
        Assert.Empty(vm.QueuedPaths);
        Assert.Equal("A.mp3", vm.SourceName);
        Assert.Contains(nameof(vm.SourceName), changed);

        vm.SetSources([A, B]);
        vm.SetSource(C);             // 1曲だけ選び直すと続く曲は消える
        Assert.Empty(vm.QueuedPaths);
        Assert.Equal(1, vm.SourceCount);
    }

    [Fact]
    public void 空の一覧や処理中は変えない_nullは例外()
    {
        var f = Ready(A);
        using var vm = f.CreateViewModel();
        Assert.Equal(0, vm.SourceCount);
        Assert.Throws<ArgumentNullException>(() => vm.SetSources(null!));

        vm.SetSources([" ", ""]);
        Assert.Null(vm.SourcePath);

        vm.SetSource(A);
        var during = new List<int>();
        f.ModelFactory = _ => new FakeStemModel { OnRun = _ => { vm.SetSources([B, C]); during.Add(vm.SourceCount); } };
        _ = vm.SeparateAsync();
        Assert.All(during, n => Assert.Equal(1, n));
        Assert.Equal(A, vm.SourcePath);
    }

    [Fact]
    public void 曲を選ぶ画面は複数選べる()
    {
        var f = Ready();
        using var vm = f.CreateViewModel();

        f.Dialogs.OpenResults.Enqueue([A, B]);
        vm.ChooseFileCommand.Execute(null);
        Assert.Equal("A.mp3 ほか 1 曲", vm.SourceName);

        f.Dialogs.OpenResults.Enqueue([]);   // キャンセル
        vm.ChooseFileCommand.Execute(null);
        Assert.Equal(2, vm.SourceCount);
    }

    // ───────────── まとめて分離 ─────────────

    [Fact]
    public async Task 選んだ順に分離し_最後の曲を読み込み_まとめて知らせる()
    {
        var f = Ready(A, B, C);
        using var vm = f.CreateViewModel();
        vm.SetSources([A, B, C]);
        f.Dispatcher.Immediate = true;
        var texts = new List<string>();
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.StatusText)) texts.Add(vm.StatusText); };

        await vm.SeparateAsync();

        Assert.Equal(new[] { "A", "B", "C" }, vm.Results.Select(r => r.SongName).OrderBy(n => n));
        Assert.Equal(Path.Combine(Save, "C"), vm.ResultFolder);
        Assert.StartsWith("3 曲を分離しました（", vm.StatusText);
        Assert.DoesNotContain("飛ばしました", vm.StatusText);
        Assert.DoesNotContain("できませんでした", vm.StatusText);
        Assert.Contains(texts, t => t.StartsWith("分離しています… 2/3 曲目「B.mp3」", StringComparison.Ordinal));   // 窓の中の文（ステータスバーは全体の割合だけ）
        Assert.Contains(f.Status.Messages, m => m.StartsWith("パート分離が終わりました（3 曲、", StringComparison.Ordinal));
        Assert.Single(f.OpenedModels);   // モデルは1回だけ開いて使い回す
        Assert.Empty(f.Dialogs.Errors);
        Assert.Equal(0, f.Dialogs.ConfirmCount);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task 分離済みの曲は尋ねずに飛ばす()
    {
        var f = Ready(A, B);
        using (var first = f.CreateViewModel())
        {
            first.SetSource(A);
            await first.SeparateAsync();
        }

        using var vm = f.CreateViewModel();
        vm.SetSources([A, B]);
        await vm.SeparateAsync();

        Assert.Equal(0, f.Dialogs.ConfirmCount);
        Assert.StartsWith("1 曲を分離しました", vm.StatusText);
        Assert.Contains("分離済みの 1 曲は飛ばしました。", vm.StatusText);
        Assert.Equal(Path.Combine(Save, "B"), vm.ResultFolder);
    }

    [Fact]
    public async Task 全部分離済みなら分離しない()
    {
        var f = Ready(A, B);
        using (var first = f.CreateViewModel())
        {
            first.SetSources([A, B]);
            await first.SeparateAsync();
        }

        f.OpenedModels.Clear();
        using var vm = f.CreateViewModel();
        vm.SetSources([A, B]);
        await vm.SeparateAsync();

        Assert.Equal("選んだ 2 曲はすべて4パートで分離済みです。「分離済みの曲」から開けます。", vm.StatusText);
        Assert.Empty(f.OpenedModels);
        Assert.False(vm.HasStems);
    }

    [Fact]
    public async Task 分離できない曲があっても次へ進み_最後にまとめて知らせる()
    {
        var f = Ready(A, C);   // B は開けない
        using var vm = f.CreateViewModel();
        vm.SetSources([A, B, C]);

        await vm.SeparateAsync();

        Assert.StartsWith("2 曲を分離しました", vm.StatusText);
        Assert.Contains("1 曲は分離できませんでした。", vm.StatusText);
        Assert.Contains(f.Dialogs.Errors, e => e.StartsWith("分離できなかった曲があります。\nB.mp3：", StringComparison.Ordinal));
        Assert.Equal(Path.Combine(Save, "C"), vm.ResultFolder);
        Assert.Contains(f.Logger.Messages, m => m.StartsWith("ERROR パート分離に失敗しました", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 全部分離できなければ何も読み込まず完了の確認も出さない()
    {
        var f = Ready();
        using var vm = f.CreateViewModel(windowOpen: false);
        vm.SetSources([A, B]);

        await vm.SeparateAsync();

        Assert.StartsWith("0 曲を分離しました", vm.StatusText);
        Assert.False(vm.HasStems);
        Assert.Equal(0, f.Dialogs.ConfirmCount);
    }

    [Fact]
    public async Task 窓を閉じていれば最後に1回だけ知らせる()
    {
        var f = Ready(A, B);
        f.Dialogs.ConfirmResult = false;
        using var vm = f.CreateViewModel(windowOpen: false);
        vm.SetSources([A, B]);

        await vm.SeparateAsync();

        Assert.Equal(1, f.Dialogs.ConfirmCount);
        Assert.Contains("「B」のパート分離が終わりました。", f.Dialogs.ConfirmMessages[0]);
    }

    [Fact]
    public async Task 途中で中止すると残りもやめ_分離できた曲は読み込む()
    {
        var f = Ready(A, B, C);
        using var vm = f.CreateViewModel(windowOpen: false);
        vm.SetSources([A, B, C]);
        // 2曲目の途中で中止（曲を開くのは、空き容量の見積もりで3曲＋分離で A・B の5回目）
        f.ModelFactory = _ => new FakeStemModel { OnRun = _ => { if (f.Decoders.Count == 5) vm.CancelCommand.Execute(null); } };

        await vm.SeparateAsync();

        Assert.Equal("分離を中止しました（1 曲は分離できています）。", vm.StatusText);
        Assert.Equal(Path.Combine(Save, "A"), vm.ResultFolder);
        Assert.Single(vm.Results);
        Assert.Equal(0, f.Dialogs.ConfirmCount);   // 中止したときは知らせない
    }

    [Fact]
    public async Task 一曲目で中止すると何も読み込まない()
    {
        var f = Ready(A, B);
        using var vm = f.CreateViewModel();
        vm.SetSources([A, B]);
        f.ModelFactory = _ => new FakeStemModel { OnRun = _ => vm.CancelCommand.Execute(null) };

        await vm.SeparateAsync();

        Assert.Equal("分離を中止しました。", vm.StatusText);
        Assert.False(vm.HasStems);
    }

    [Fact]
    public async Task モデルが壊れていれば残りもやめる()
    {
        var f = Ready(A, B);
        using var vm = f.CreateViewModel();
        vm.SetSources([A, B]);
        f.ModelFactory = _ => throw new InvalidDataException("壊れたモデル");

        await vm.SeparateAsync();

        Assert.Equal("AI モデルを開けませんでした。", vm.StatusText);
        Assert.Single(f.OpenedModels);
        Assert.Contains(f.ModelPath, f.Deleted);
    }

    [Fact]
    public async Task GPUで失敗したら次の曲からCPUだけで計算する()
    {
        var f = Ready(A, B);
        using var vm = f.CreateViewModel();
        vm.SelectedDevice = vm.DeviceOptions.Single(o => o.Device == AiDevice.Auto);
        vm.SetSources([A, B]);
        int opened = 0;
        f.ModelFactory = _ => opened++ == 0
            ? new FakeStemModel { FallbackReason = new InvalidOperationException("8007000E") }
            : new FakeStemModel();

        await vm.SeparateAsync();

        Assert.Equal(AiDevice.Auto, f.OpenedModelCompute[0].Device);
        Assert.Equal(AiDevice.CpuOnly, f.OpenedModelCompute[1].Device);
        Assert.Contains("次からは「CPU だけ」で計算します", vm.StatusText);
        Assert.StartsWith("2 曲を分離しました", vm.StatusText);
    }

    // ───────────── 空き容量・ステータスバーの進み具合（main の #183・#181 と合わせる） ─────────────

    [Fact]
    public async Task 空き容量は選んだ曲の長さを足して1回だけ確かめる_いいえなら分離しない()
    {
        var f = Ready();
        f.AddSong(A, 300, TimeSpan.FromSeconds(60));
        f.AddSong(B, 300, TimeSpan.FromSeconds(60));
        f.FreeSpace.Free = 10 * MusicSoftware.Core.DataStorage.FreeSpaceCheck.MB;
        f.Dialogs.ConfirmResult = false;
        using var vm = f.CreateViewModel();
        vm.SetSources([A, B]);

        await vm.SeparateAsync();

        // 120 秒 × 5 ファイル × 44100 × 2ch × 4 バイト
        Assert.Contains("パート分離に使う量（目安）：201.9 MB", Assert.Single(f.Dialogs.ConfirmMessages));
        Assert.Empty(f.OpenedModels);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public void 空き容量_長さが分からない曲は見積もりに入れない()
    {
        var f = Ready();
        f.AddSong(A, 300, TimeSpan.FromSeconds(60));   // C は登録しない（開けない）
        f.FreeSpace.Free = 10 * MusicSoftware.Core.DataStorage.FreeSpaceCheck.MB;
        f.Dialogs.ConfirmResult = false;
        using var vm = f.CreateViewModel();

        Assert.False(vm.ConfirmSeparationSpace([A, C], StemLayout.Four));

        Assert.Contains("パート分離に使う量（目安）：100.9 MB", Assert.Single(f.Dialogs.ConfirmMessages));
        Assert.Contains(f.Logger.Messages, m => m.Contains("空き容量の見積もりのために曲を開けませんでした"));
    }

    [Fact]
    public void 空き容量_どの曲も長さが分からなければ確かめずに進む()
    {
        var f = Ready();
        f.FreeSpace.Free = 1;
        using var vm = f.CreateViewModel();

        Assert.True(vm.ConfirmSeparationSpace([A, C], StemLayout.Four));

        Assert.Empty(f.FreeSpace.Paths);
        Assert.Equal(0, f.Dialogs.ConfirmCount);
    }

    [Fact]
    public async Task ステータスバーには全体の進み具合を出し_全部できたら終わったと知らせる()
    {
        var f = Ready(A, B);
        using var vm = f.CreateViewModel();
        vm.SetSources([A, B]);
        var fractions = new List<double>();
        var completed = new List<string>();
        f.Tasks.Changed += (_, _) =>
        {
            if (f.Tasks.Running.Count == 1 && f.Tasks.Running[0].Fraction is double v)
            {
                fractions.Add(v);
            }
        };
        f.Tasks.Completed += (_, t) => completed.Add(t.Name);

        await vm.SeparateAsync();

        Assert.NotEmpty(fractions);
        Assert.All(fractions, v => Assert.InRange(v, 0, 1));
        Assert.Contains(fractions, v => v <= 0.5);   // 1曲目の間は半分まで
        Assert.Contains(fractions, v => v > 0.5);    // 2曲目に入ると半分より先
        Assert.Equal(new[] { "パート分離" }, completed);
        Assert.Empty(f.Tasks.Running);
    }

    [Fact]
    public async Task 分離できない曲があればタスクバーでは終わったと知らせない()
    {
        var f = Ready(A);   // B は開けない
        using var vm = f.CreateViewModel();
        vm.SetSources([A, B]);
        var completed = new List<string>();
        f.Tasks.Completed += (_, t) => completed.Add(t.Name);

        await vm.SeparateAsync();

        Assert.StartsWith("1 曲を分離しました", vm.StatusText);
        Assert.Empty(completed);
        Assert.Empty(f.Tasks.Running);
    }
}
