using System.Text.Json;
using MusicSoftware.Audio.Effects.Guitar;
using MusicSoftware.Recorder.Effects;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Tests;

/// <summary>録音・エフェクトモードでのギター機能（ペダルボードの保存・試聴の写し・内蔵プリセット・画面）のテスト。</summary>
public class GuitarRecorderTests : ViewModelTestBase
{
    private const int Rate = 48000;

    // ───────────── 保存内容（入れ子） ─────────────

    [Fact]
    public void 画面_系統の表示はnullを受け付けない()
    {
        Assert.Throws<ArgumentNullException>(() => new PedalBranchViewModel(null!));
    }


    [Fact]
    public void 保存内容_ペダルボードは系統ごとのペダルも往復する_他のエフェクトはBranchesなし()
    {
        var chain = new EffectChain();
        var board = new PedalboardEffect();
        board.Parameters[0].Value = 1;
        var wah = new WahEffect { Enabled = false };
        wah.Parameters[1].Value = 80;
        board.A.Add(wah);
        board.A.Add(new DistortionEffect());
        board.B.Add(new ChorusEffect());
        chain.Add(new AmpEffect());
        chain.Add(board);

        List<EffectState> states = EffectChainSerializer.ToStates(chain);
        Assert.Null(states[0].Branches);
        Assert.Equal(2, states[1].Branches!.Count);

        // JSON を通しても戻る
        string json = JsonSerializer.Serialize(states);
        List<IEffect> restored = EffectChainSerializer.CreateEffects(JsonSerializer.Deserialize<List<EffectState>>(json));
        var restoredBoard = Assert.IsType<PedalboardEffect>(restored[1]);
        Assert.True(restoredBoard.IsDual);
        Assert.Equal(new[] { WahEffect.Id, DistortionEffect.Id }, restoredBoard.A.Pedals.Select(p => p.TypeId));
        Assert.False(restoredBoard.A.Pedals[0].Enabled);
        Assert.Equal(80, restoredBoard.A.Pedals[0].Parameters[1].Value);
        Assert.Equal(new[] { ChorusEffect.Id }, restoredBoard.B.Pedals.Select(p => p.TypeId));
    }

    [Fact]
    public void 保存内容_系統がない古い形式や足りない形式でも読める_入れ子と知らない種類は飛ばす()
    {
        List<IEffect> effects = EffectChainSerializer.CreateEffects(
        [
            new EffectState { Type = PedalboardEffect.Id },   // Branches なし
            new EffectState
            {
                Type = PedalboardEffect.Id,
                Branches = [[new EffectState { Type = "unknown" }, new EffectState { Type = PedalboardEffect.Id }, new EffectState { Type = WahEffect.Id }]],
            },
            new EffectState { Type = AmpEffect.GuitarId, Branches = [[new EffectState { Type = WahEffect.Id }]] },   // ペダルボード以外の Branches は無視
        ]);
        var empty = Assert.IsType<PedalboardEffect>(effects[0]);
        Assert.Empty(empty.A.Pedals);
        Assert.Empty(empty.B.Pedals);
        var partial = Assert.IsType<PedalboardEffect>(effects[1]);
        Assert.Equal(new[] { WahEffect.Id }, partial.A.Pedals.Select(p => p.TypeId));
        Assert.Empty(partial.B.Pedals);
        Assert.IsType<AmpEffect>(effects[2]);
    }

    // ───────────── 試聴の写し ─────────────

    [Fact]
    public void 試聴の写し_ペダルボードの中のペダルも同じ値でかかる()
    {
        var chain = new EffectChain();
        var board = new PedalboardEffect();
        var dist = new DistortionEffect();
        dist.Parameters[0].Value = 40;
        dist.Parameters[1].Value = 0;
        board.A.Add(dist);
        chain.Add(board);
        float[] input = Enumerable.Repeat(0.1f, 100).ToArray();
        var p = new MirroredEffectChainSampleProvider(chain, new ArraySampleProvider(input, Rate, 1), () => true);
        var buffer = new float[100];
        p.Read(buffer);
        Assert.All(buffer, v => Assert.Equal(MathF.Tanh(10f), v, 4));
        Assert.Equal(0, dist.SampleRate);   // 元のペダルは使っていない
    }

    // ───────────── 内蔵プリセット ─────────────

    [Fact]
    public void 内蔵_名前は頭に内蔵が付き6つ()
    {
        Assert.Equal(6, BuiltInPresets.Names.Count);
        Assert.All(BuiltInPresets.Names, n => Assert.StartsWith(BuiltInPresets.Prefix, n));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("ボーカル", false)]
    [InlineData("［内蔵］ギター クリーン", true)]
    [InlineData("［内蔵］", true)]
    public void 内蔵_名前で見分ける(string? name, bool expected)
    {
        Assert.Equal(expected, BuiltInPresets.IsBuiltIn(name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("ギター クリーン")]   // 頭に「［内蔵］」がない
    [InlineData("［内蔵］ない名前")]
    public void 内蔵_見つからなければnull(string? name)
    {
        Assert.Null(BuiltInPresets.Find(name));
    }

    [Fact]
    public void 内蔵_すべて作れる種類だけでできていて_呼ぶたびに別のものを返す()
    {
        foreach (string name in BuiltInPresets.Names)
        {
            EffectPreset preset = BuiltInPresets.Find(name)!;
            Assert.Equal(name, preset.Name);
            List<IEffect> effects = EffectChainSerializer.CreateEffects(preset.Effects);
            Assert.Equal(preset.Effects.Count, effects.Count);
            Assert.Contains(effects, e => e is AmpEffect);
            Assert.Contains(effects, e => e is CabinetEffect);
            foreach (PedalboardEffect board in effects.OfType<PedalboardEffect>())
            {
                int states = preset.Effects.Single(s => s.Type == PedalboardEffect.Id).Branches!.Sum(b => b.Count);
                Assert.Equal(states, board.A.Pedals.Count + board.B.Pedals.Count);
            }
        }

        EffectPreset first = BuiltInPresets.Find(BuiltInPresets.Names[0])!;
        first.Effects.Clear();
        first = BuiltInPresets.Find(BuiltInPresets.Names[0])!;
        Assert.NotEmpty(first.Effects);
    }

    // ───────────── 画面（プリセット） ─────────────

    [Fact]
    public void 画面_内蔵プリセットを読み込める_削除はできない()
    {
        using RecorderViewModel vm = Create();
        string name = BuiltInPresets.Names.First(n => n.Contains("ハイゲイン", StringComparison.Ordinal));
        vm.SelectedPreset = name;
        Assert.True(vm.LoadPresetCommand.CanExecute(null));
        Assert.False(vm.DeletePresetCommand.CanExecute(null));
        vm.LoadPresetCommand.Execute(null);
        Assert.Equal(new[] { "ノイズゲート", "ギターアンプ", "キャビネット", "ディレイ" }, vm.Effects.Select(e => e.Name));
        Assert.Equal(2, ((AmpEffect)vm.Chain.Effects[1]).Parameters[0].Value);
    }

    [Fact]
    public void 画面_内蔵と同じ頭の名前では保存できない()
    {
        using RecorderViewModel vm = Create();
        vm.PresetName = BuiltInPresets.Prefix + "わたしの";
        vm.SavePresetCommand.Execute(null);
        Assert.Contains("内蔵プリセット用", Env.Dialogs.Errors.Single().Message);
        Assert.Equal(BuiltInPresets.Names, vm.Presets);
    }

    [Fact]
    public void 画面_自分のプリセットは削除できる()
    {
        using RecorderViewModel vm = Create();
        vm.PresetName = "自分";
        vm.SavePresetCommand.Execute(null);
        Assert.Equal("自分", vm.SelectedPreset);
        Assert.True(vm.DeletePresetCommand.CanExecute(null));
    }

    // ───────────── 画面（ペダルボード） ─────────────

    private static EffectViewModel AddBoard(RecorderViewModel vm)
    {
        vm.SelectedEffectType = vm.EffectTypes.Single(t => t.TypeId == PedalboardEffect.Id);
        vm.AddEffectCommand.Execute(null);
        return vm.Effects[^1];
    }

    [Fact]
    public void 画面_ペダルボードだけ系統の欄がある()
    {
        using RecorderViewModel vm = Create();
        Assert.False(vm.Effects[0].IsPedalboard);
        Assert.Empty(vm.Effects[0].Branches);
        EffectViewModel board = AddBoard(vm);
        Assert.True(board.IsPedalboard);
        Assert.Equal(new[] { "系統 A", "系統 B" }, board.Branches.Select(b => b.Title));
        Assert.DoesNotContain(board.Branches[0].PedalTypes, t => t.TypeId == PedalboardEffect.Id);
    }

    [Fact]
    public void 画面_ペダルは種類を選ぶまで追加できない_追加すると並ぶ()
    {
        using RecorderViewModel vm = Create();
        PedalBranchViewModel a = AddBoard(vm).Branches[0];
        Assert.False(a.AddPedalCommand.CanExecute(null));
        a.SelectedPedalType = a.PedalTypes.Single(t => t.TypeId == WahEffect.Id);
        a.SelectedPedalType = a.SelectedPedalType;   // 同じ値は何もしない
        Assert.True(a.AddPedalCommand.CanExecute(null));
        a.AddPedalCommand.Execute(null);
        a.SelectedPedalType = a.PedalTypes.Single(t => t.TypeId == DistortionEffect.Id);
        a.AddPedalCommand.Execute(null);
        Assert.Equal(new[] { "ワウ", "ディストーション" }, a.Pedals.Select(p => p.Effect.Name));
        Assert.Equal(new[] { "ワウ", "ディストーション" }, a.Branch.Pedals.Select(p => p.Name));
    }

    [Fact]
    public void 画面_ペダルの並べ替えは端で押せない_取り外せる()
    {
        using RecorderViewModel vm = Create();
        PedalBranchViewModel b = AddBoard(vm).Branches[1];
        b.Branch.ReplaceAll([new WahEffect(), new ChorusEffect(), new DelayEffect()]);
        Assert.False(b.Pedals[0].MoveUpCommand.CanExecute(null));
        Assert.True(b.Pedals[0].MoveDownCommand.CanExecute(null));
        Assert.True(b.Pedals[2].MoveUpCommand.CanExecute(null));
        Assert.False(b.Pedals[2].MoveDownCommand.CanExecute(null));

        b.Pedals[0].MoveDownCommand.Execute(null);
        Assert.Equal(new[] { "コーラス", "ワウ", "ディレイ" }, b.Pedals.Select(p => p.Effect.Name));
        b.Pedals[2].MoveUpCommand.Execute(null);
        Assert.Equal(new[] { "コーラス", "ディレイ", "ワウ" }, b.Pedals.Select(p => p.Effect.Name));
        b.Pedals[1].RemoveCommand.Execute(null);
        Assert.Equal(new[] { "コーラス", "ワウ" }, b.Pedals.Select(p => p.Effect.Name));

        // ペダルの ON/OFF とつまみは EffectViewModel 経由で元のペダルに届く
        b.Pedals[0].Effect.Enabled = false;
        Assert.False(b.Branch.Pedals[0].Enabled);
    }

    [Fact]
    public void 画面_作り直した古い表示は系統の変更を受け取らない()
    {
        using RecorderViewModel vm = Create();
        EffectViewModel old = AddBoard(vm);
        PedalBranchViewModel oldA = old.Branches[0];
        vm.MoveEffectUpCommand.Execute(old);   // 並びが変わり、表示が作り直される
        Assert.NotSame(old, vm.Effects[^2]);
        PedalBranchViewModel newA = vm.Effects[^2].Branches[0];

        newA.Branch.Add(new WahEffect());
        Assert.Empty(oldA.Pedals);
        Assert.Single(newA.Pedals);
    }

    [Fact]
    public void 画面_ペダルボードは設定に保存され_次に開いたときに戻る()
    {
        using (RecorderViewModel vm = Create())
        {
            EffectViewModel board = AddBoard(vm);
            board.Branches[0].Branch.Add(new WahEffect());
            vm.SaveState();
        }

        using RecorderViewModel reopened = Create();
        var restored = Assert.IsType<PedalboardEffect>(reopened.Chain.Effects[^1]);
        Assert.Equal(WahEffect.Id, Assert.Single(restored.A.Pedals).TypeId);
    }
}
