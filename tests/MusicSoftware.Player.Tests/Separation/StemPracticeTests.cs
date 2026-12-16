using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Features;
using MusicSoftware.Player.Playback;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Tests.Fakes;
using NAudio.Wave;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>パートごとに聞きながら速度・キー・A-B リピートを使う（Issue #174 の改善案3）のテスト。</summary>
public class StemPracticeTests
{
    // ───────────── StemMixPlayer ─────────────

    private static (FakeAudioOutput Output, StemMixPlayer Player) Player(int frames = 44100)
    {
        var output = new FakeAudioOutput();
        var player = new StemMixPlayer(output, _ => new ArrayDecoder(Enumerable.Range(0, frames * 2).Select(i => (i % 200) / 200f).ToArray()));
        return (output, player);
    }

    private static float[] Read(ISampleProvider source, int samples)
    {
        var buffer = new float[samples];
        Assert.Equal(samples, source.Read(buffer));
        return buffer;
    }

    [Fact]
    public void 標準の速度とキーでは元の音のまま混ぜる()
    {
        var (output, player) = Player();
        using var _ = player;
        player.Load(["a"]);
        player.Play();

        ISampleProvider source = output.Sources.Single().Source;
        float[] read = Read(source, 400);

        Assert.Equal(Enumerable.Range(0, 400).Select(i => (i % 200) / 200f), read);
        Assert.Equal(SpeedPitchPath.Bypass, player.SpeedPitch!.LastPath);
        Assert.Same(player.SpeedPitch, source);   // 共通ミキサーには速度・キーの段を登録する
    }

    [Fact]
    public void 速度とキーは範囲に収め_読み込む前に決めた値も使う()
    {
        var (_, player) = Player();
        using var _ = player;
        Assert.Null(player.SpeedPitch);

        player.Speed = 5;
        player.Semitones = -20;
        Assert.Equal(SpeedPitchSampleProvider.MaxSpeed, player.Speed);
        Assert.Equal(SpeedPitchSampleProvider.MinSemitones, player.Semitones);

        player.Load(["a"]);
        Assert.Equal(2.0, player.SpeedPitch!.Speed);
        Assert.Equal(-12, player.SpeedPitch.Semitones);

        player.Speed = 0.1;
        player.Semitones = 30;
        Assert.Equal(0.5, player.SpeedPitch.Speed);
        Assert.Equal(12, player.SpeedPitch.Semitones);

        player.Unload();
        Assert.Null(player.SpeedPitch);
        Assert.Equal(0.5, player.Speed);   // 読み込み直しても引き継ぐ
        player.Load(["a"]);
        Assert.Equal(0.5, player.SpeedPitch!.Speed);
    }

    [Fact]
    public void 共通ミキサーに登録できなければ速度とキーの段も残さない()
    {
        var (output, player) = Player();
        using var _ = player;
        output.ThrowOnAdd = true;

        Assert.Throws<ArgumentException>(() => player.Load(["a"]));

        Assert.Null(player.SpeedPitch);
        Assert.False(player.IsLoaded);
        player.Position = TimeSpan.FromSeconds(1);   // 読み込んでいなければ何もしない
    }

    [Fact]
    public void 速くすると曲が速く進み_遅くすると遅く進む()
    {
        var (output, player) = Player();
        using var _ = player;
        player.Load(["a"]);
        player.Speed = 2.0;
        player.Play();
        ISampleProvider source = output.Sources.Single().Source;

        Read(source, 2 * 4410);   // 0.1 秒分を出す
        Assert.True(player.Position.TotalSeconds > 0.15, $"2倍なら約0.2秒進む（{player.Position.TotalSeconds}）");

        player.Position = TimeSpan.Zero;
        player.Speed = 0.5;
        Read(source, 2 * 4410);
        Assert.True(player.Position.TotalSeconds < 0.1, $"0.5倍なら0.1秒より進まない（{player.Position.TotalSeconds}）");
        Assert.Equal(SpeedPitchPath.Shift, player.SpeedPitch!.LastPath);
    }

    [Fact]
    public void 速度とキーが打ち消し合うときは再サンプリングだけ()
    {
        var (output, player) = Player();
        using var _ = player;
        player.Load(["a"]);
        player.Speed = 2.0;
        player.Semitones = 12;   // 2倍の速さで1オクターブ上 → ずらす必要がない
        player.Play();

        Read(output.Sources.Single().Source, 64);

        Assert.Equal(SpeedPitchPath.RateOnly, player.SpeedPitch!.LastPath);
    }

    // ───────────── ViewModel ─────────────

    private static readonly string Folder = Path.Combine(SeparationFixture.SaveFolder, "曲");

    private static SeparationFixture WithStems(int frames = 44100 * 3)
    {
        var f = new SeparationFixture();
        byte[] wav = SeparationFixture.MakeWav(new float[frames * 2]);
        foreach (StemKind kind in StemKinds.All)
        {
            f.Files[Path.Combine(Folder, StemKinds.FileName(kind))] = wav;
        }

        f.Dialogs.FolderResult = Folder;
        return f;
    }

    [Fact]
    public void はじめのキーと速度とA_B()
    {
        using var vm = new SeparationFixture().CreateViewModel();
        Assert.Equal(0, vm.PitchSemitones);
        Assert.Equal("0", vm.PitchText);
        Assert.Equal(1.0, vm.Speed);
        Assert.Equal("1.00倍", vm.SpeedText);
        Assert.Equal(ABRepeatState.Off, vm.ABRepeatState);
        Assert.Equal("A-B リピート：なし", vm.ABRepeatText);
        Assert.False(vm.ABRepeatCommand.CanExecute(null));   // パートを読み込むまで押せない
    }

    [Theory]
    [InlineData(3, 3, "+3")]
    [InlineData(-2, -2, "-2")]
    [InlineData(20, 12, "+12")]
    [InlineData(-20, -12, "-12")]
    public void キーを変えると範囲に収めて表示する(int value, int expected, string text)
    {
        using var vm = new SeparationFixture().CreateViewModel();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.PitchSemitones = value;

        Assert.Equal(expected, vm.PitchSemitones);
        Assert.Equal(text, vm.PitchText);
        Assert.Equal(new[] { nameof(vm.PitchSemitones), nameof(vm.PitchText) }, changed);

        changed.Clear();
        vm.PitchSemitones = expected;   // 同じ値なら知らせない
        Assert.Empty(changed);

        vm.ResetPitchCommand.Execute(null);
        Assert.Equal(0, vm.PitchSemitones);
    }

    [Theory]
    [InlineData(0.77, 0.75, "0.75倍")]
    [InlineData(1.23, 1.25, "1.25倍")]
    [InlineData(3.0, 2.0, "2.00倍")]
    [InlineData(0.1, 0.5, "0.50倍")]
    public void 速度は005刻みで範囲に収めて表示する(double value, double expected, string text)
    {
        using var vm = new SeparationFixture().CreateViewModel();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.Speed = value;

        Assert.Equal(expected, vm.Speed);
        Assert.Equal(text, vm.SpeedText);
        Assert.Equal(new[] { nameof(vm.Speed), nameof(vm.SpeedText) }, changed);

        changed.Clear();
        vm.Speed = expected + 0.01;   // 丸めると同じ値なら知らせない
        Assert.Empty(changed);

        vm.ResetSpeedCommand.Execute(null);
        Assert.Equal(1.0, vm.Speed);
    }

    [Fact]
    public void A_Bは_A_B_解除と進み_BがAより前なら知らせる()
    {
        SeparationFixture f = WithStems();
        using var vm = f.CreateViewModel();
        vm.OpenResultCommand.Execute(null);
        Assert.True(vm.ABRepeatCommand.CanExecute(null));

        vm.PositionSeconds = 1.0;
        vm.ABRepeatCommand.Execute(null);
        Assert.Equal(ABRepeatState.PointASet, vm.ABRepeatState);
        Assert.Equal("A=0:01（B を待っています）", vm.ABRepeatText);

        vm.PositionSeconds = 0.5;    // A より前
        vm.ABRepeatCommand.Execute(null);
        Assert.Equal(ABRepeatState.PointASet, vm.ABRepeatState);
        Assert.Equal("B は A より後ろの位置で設定してください。", vm.StatusText);

        vm.PositionSeconds = 2.0;
        vm.ABRepeatCommand.Execute(null);
        Assert.Equal(ABRepeatState.Active, vm.ABRepeatState);
        Assert.Equal("A=0:01 ～ B=0:02", vm.ABRepeatText);

        vm.ABRepeatCommand.Execute(null);
        Assert.Equal(ABRepeatState.Off, vm.ABRepeatState);
    }

    [Fact]
    public void A_B中にBを過ぎるとAへ戻る_過ぎていなければ戻らない()
    {
        SeparationFixture f = WithStems();
        using var vm = f.CreateViewModel();
        vm.OpenResultCommand.Execute(null);
        vm.PositionSeconds = 1.0;
        vm.ABRepeatCommand.Execute(null);
        vm.PositionSeconds = 2.0;
        vm.ABRepeatCommand.Execute(null);

        vm.PositionSeconds = 1.5;
        vm.Tick();
        Assert.Equal(1.5, vm.PositionSeconds, 2);

        vm.PositionSeconds = 2.2;
        vm.Tick();
        Assert.Equal(1.0, vm.PositionSeconds, 2);
    }

    [Fact]
    public void 別の結果を読み込むとA_Bは解除し_速度とキーは引き継ぐ()
    {
        SeparationFixture f = WithStems();
        using var vm = f.CreateViewModel();
        vm.OpenResultCommand.Execute(null);
        vm.Speed = 0.75;
        vm.PitchSemitones = -2;
        vm.ABRepeatCommand.Execute(null);
        Assert.Equal(ABRepeatState.PointASet, vm.ABRepeatState);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.OpenResultCommand.Execute(null);

        Assert.Equal(ABRepeatState.Off, vm.ABRepeatState);
        Assert.Contains(nameof(vm.ABRepeatText), changed);
        Assert.Equal(0.75, vm.Speed);
        Assert.Equal(-2, vm.PitchSemitones);
        Assert.Equal(0.75, f.Output.Sources.Last().Source is SpeedPitchSampleProvider sp ? sp.Speed : 0);
    }

    [Fact]
    public void パートが無いときの定期処理ではA_Bを確かめない()
    {
        using var vm = new SeparationFixture().CreateViewModel();
        vm.Tick();   // 落ちない
        Assert.False(vm.HasStems);
    }
}
