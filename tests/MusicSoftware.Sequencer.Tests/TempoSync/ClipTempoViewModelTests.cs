using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Services;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.AudioTracks;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests.TempoSync;

/// <summary>
/// 音声クリップを曲のテンポに合わせる（Issue #166）の画面側のテスト（U-CT-30〜）：
/// 右クリックのメニュー・元のテンポの変更と元に戻す・自動で調べる・テンポを変えたときの知らせ・素材ブラウザの BPM・クリップの編集。
/// 120 BPM・480 ティック/拍、ピアノロールの初期表示は 0.1 ピクセル/ティック、グリッドは 120 ティック。
/// </summary>
public sealed class ClipTempoViewModelTests : IDisposable
{
    private const double Body = 50;
    private const double Band = 10;

    private readonly TestEnvironment _env = new();
    private readonly TempDir _dir = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    private AudioClipEditor E => Vm.AudioClipEditor;

    public void Dispose()
    {
        _vm?.Dispose();
        _dir.Dispose();
    }

    private static double X(long tick) => tick * 0.1;

    /// <summary>1 秒の音声トラックを 480 に置いて選ぶ。</summary>
    private AudioClipRegion AddClip(double? sourceTempo = null, string name = "a.wav")
    {
        string wav = AudioTrackTestData.WriteWav(_dir.File(name), 1);
        Assert.Equal(1, Vm.AddAudioTracks(new[] { new AudioTrackSource("", wav, 480, sourceTempo) }).Added);
        return Vm.Document.SelectedTrack!.Clips[0];
    }

    /// <summary>決まった BPM で打音が鳴る WAV（ステレオ 48kHz）を書く。</summary>
    private string WriteClicks(string name, double bpm, double seconds)
    {
        const int rate = 48000;
        int frames = (int)(seconds * rate);
        var samples = new float[frames * 2];
        int step = (int)Math.Round(60.0 / bpm * rate);
        for (int start = 0; start < frames; start += step)
        {
            for (int i = 0; i < 400 && start + i < frames; i++)
            {
                float v = (float)(0.9 * Math.Exp(-i / 60.0) * Math.Sin(2 * Math.PI * 1000 * i / rate));
                samples[(start + i) * 2] = v;
                samples[((start + i) * 2) + 1] = v;
            }
        }

        string path = _dir.File(name);
        using var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(rate, 2));
        writer.WriteSamples(samples, 0, samples.Length);
        return path;
    }

    private static PianoRollMenuItem Find(IReadOnlyList<PianoRollMenuItem> items, string header) =>
        items.Single(i => i.Header.Contains(header, StringComparison.Ordinal));

    // ───────── 元のテンポの変更 ─────────

    [Fact]
    public void U_CT_30_元のテンポと合わせる設定を変える_名前ごとに元に戻せる()
    {
        AudioClipRegion clip = AddClip();
        Assert.Throws<ArgumentNullException>(() => Vm.SetClipTempo(null!, 120, true));

        // 元のテンポが分からないまま合わせようとしても合わせない（変わらない）
        Assert.False(Vm.SetClipTempo(clip, null, true));

        Assert.True(Vm.SetClipTempo(clip, 100, false));
        Assert.Equal("音声クリップの元のテンポの変更", Vm.Document.History.UndoName);
        Assert.True(Vm.SetClipTempo(clip, 100, true));
        Assert.Equal("音声クリップを曲のテンポに合わせる", Vm.Document.History.UndoName);
        Assert.True(Vm.SetClipTempo(clip, 100, false));
        Assert.Equal("音声クリップのテンポ合わせをやめる", Vm.Document.History.UndoName);
        Assert.False(Vm.SetClipTempo(clip, 100, false));

        Assert.True(Vm.Undo());
        Assert.Equal((100.0, true), (clip.SourceTempo!.Value, clip.FollowTempo));
        Assert.True(Vm.Undo());
        Assert.True(Vm.Undo());
        Assert.Equal((null, false), (clip.SourceTempo, clip.FollowTempo));
        Assert.True(Vm.Redo());
        Assert.Equal(100, clip.SourceTempo);
    }

    [Fact]
    public void U_CT_31_合わせるの切り替え_元のテンポが分からなければ何もしない()
    {
        AudioClipRegion clip = AddClip();
        Assert.Throws<ArgumentNullException>(() => Vm.ToggleClipFollowTempo(null!));
        Assert.False(Vm.ToggleClipFollowTempo(clip));
        clip.SourceTempo = 90;
        Assert.True(Vm.ToggleClipFollowTempo(clip));
        Assert.True(clip.FollowTempo);
        Assert.True(Vm.ToggleClipFollowTempo(clip));
        Assert.False(clip.FollowTempo);
    }

    // ───────── 自動で調べる ─────────

    [Fact]
    public void U_CT_32_自動で調べる_分かれば合わせる()
    {
        string path = WriteClicks("loop.wav", 120, 8);
        Assert.Equal(1, Vm.AddAudioTracks(new[] { new AudioTrackSource("", path) }).Added);
        AudioClipRegion clip = Vm.Document.SelectedTrack!.Clips[0];
        Assert.Throws<ArgumentNullException>(() => Vm.DetectClipTempo(null!));
        Assert.True(Vm.DetectClipTempo(clip));
        Assert.True(clip.IsTempoSynced);
        Assert.InRange(clip.SourceTempo!.Value, 119, 121);
        Assert.Contains("曲のテンポに合わせました", _env.Status.Messages[^1]);
    }

    [Fact]
    public void U_CT_33_自動で調べる_無音なら分からない_ファイルがなければ理由を出す()
    {
        AudioClipRegion clip = AddClip();                   // 一定値の音（拍がない）
        Assert.False(Vm.DetectClipTempo(clip));
        Assert.Contains("テンポが分かりませんでした", _env.Status.Messages[^1]);
        Assert.Null(clip.SourceTempo);

        var missing = new AudioClipRegion(_dir.File("none.wav"), 0, 1, "none");
        Assert.False(Vm.DetectClipTempo(missing));
        Assert.Equal(Vm.AudioClips.LastError, _env.Status.Messages[^1]);
    }

    [Fact]
    public void U_CT_34_テンポを出す範囲_使い始めがファイルより後なら分からない()
    {
        var data = new AudioClipData(new float[2000], 48000);
        Assert.Null(SequencerViewModel.EstimateTempo(data, new AudioClipRegion("a.wav", 0, 1) { OffsetSeconds = 5 }));
        Assert.Null(SequencerViewModel.EstimateTempo(data, new AudioClipRegion("a.wav", 0, 1) { OffsetSeconds = -1 }));
    }

    // ───────── 右クリックのメニュー ─────────

    [Fact]
    public void U_CT_35_メニュー_元のテンポが分からないとき()
    {
        AudioClipRegion clip = AddClip();
        Assert.Empty(Vm.ClipMenuAt(10));                    // クリップの外
        Assert.Null(E.Selected);

        IReadOnlyList<PianoRollMenuItem> items = Vm.ClipMenuAt(X(960));
        Assert.Same(clip, E.Selected);
        PianoRollMenuItem follow = items[0];
        Assert.Equal("曲のテンポに合わせる", follow.Header);
        Assert.False(follow.IsEnabled);
        Assert.True(items[1].IsSeparator);
        Assert.Equal("元のテンポ：分からない", items[2].Header);
        Assert.False(items[2].IsEnabled);
        Assert.Equal("元のテンポを 2 倍にする", Find(items, "2 倍").Header);
        Assert.False(Find(items, "2 倍").IsEnabled);
        Assert.Equal("元のテンポを半分にする", Find(items, "半分").Header);
        Assert.False(Find(items, "半分").IsEnabled);
        Assert.DoesNotContain(Find(items, "選ぶ").Children, c => c.Header.StartsWith(ClipMenu.CheckMark, StringComparison.Ordinal));

        // 曲のテンポにする（合わせる設定は今のまま＝オフ）
        Find(items, "曲のテンポ（♩=120）").Click!();
        Assert.Equal((120.0, false), (clip.SourceTempo!.Value, clip.FollowTempo));
    }

    [Fact]
    public void U_CT_36_メニュー_元のテンポが分かるとき_各項目()
    {
        AudioClipRegion clip = AddClip(100);
        Assert.True(clip.IsTempoSynced);                    // BPM が分かる素材は最初から合わせる
        IReadOnlyList<PianoRollMenuItem> items = Vm.ClipMenuAt(X(960));
        Assert.Equal(ClipMenu.CheckMark + "曲のテンポに合わせる", items[0].Header);
        Assert.True(items[0].IsEnabled);
        Assert.Equal("元のテンポ：♩=100", items[2].Header);
        Assert.Equal("元のテンポを 2 倍にする（♩=200）", Find(items, "2 倍").Header);
        Assert.True(Find(items, "2 倍").IsEnabled);
        Assert.Equal("元のテンポを半分にする（♩=50）", Find(items, "半分").Header);
        Assert.True(Find(items, "半分").IsEnabled);
        PianoRollMenuItem choose = Find(items, "選ぶ");
        Assert.Equal(ClipMenu.TempoChoices.Count, choose.Children.Count);
        Assert.Equal(ClipMenu.CheckMark + "♩=100", choose.Children.Single(c => c.Header.StartsWith(ClipMenu.CheckMark, StringComparison.Ordinal)).Header);

        Find(items, "2 倍").Click!();
        Assert.Equal((200.0, true), (clip.SourceTempo!.Value, clip.FollowTempo));
        Vm.Undo();
        Find(items, "半分").Click!();
        Assert.Equal(50, clip.SourceTempo);
        Vm.Undo();
        choose.Children.Single(c => c.Header == "♩=128").Click!();
        Assert.Equal(128, clip.SourceTempo);
        items[0].Click!();
        Assert.False(clip.FollowTempo);
    }

    [Theory]
    [InlineData(150.0, true, true)]    // 2 倍 300（上限ちょうど）・半分 75
    [InlineData(151.0, false, true)]   // 2 倍 302 は上限を超える
    [InlineData(40.0, true, true)]     // 半分 20（下限ちょうど）
    [InlineData(39.0, true, false)]    // 半分 19.5 は下限を下回る
    public void U_CT_37_メニュー_2倍と半分は範囲に収まるときだけ選べる(double tempo, bool doubled, bool halved)
    {
        AddClip(tempo);
        IReadOnlyList<PianoRollMenuItem> items = Vm.ClipMenuAt(X(600)); // 遅いテンポでもクリップの中
        Assert.Equal(doubled, Find(items, "2 倍").IsEnabled);
        Assert.Equal(halved, Find(items, "半分").IsEnabled);
    }

    [Fact]
    public void U_CT_38_メニュー_自動で調べるを選ぶ_引数の確認()
    {
        AudioClipRegion clip = AddClip();
        Find(Vm.ClipMenuAt(X(960)), "自動で調べる").Click!();
        Assert.Contains("テンポが分かりませんでした", _env.Status.Messages[^1]);
        Assert.Throws<ArgumentNullException>(() => ClipMenu.Build(null!, clip));
        Assert.Throws<ArgumentNullException>(() => ClipMenu.Build(Vm, null!));
    }

    [Fact]
    public void U_CT_39_合わせるクリップの名前には印を付ける()
    {
        var clip = new AudioClipRegion("a.wav", 0, 1);
        Assert.Equal("ドラム", ClipHints.TempoMark(clip, "ドラム"));
        clip.SourceTempo = 120;
        clip.FollowTempo = true;
        Assert.Equal("ドラム ♩", ClipHints.TempoMark(clip, "ドラム"));
        Assert.Throws<ArgumentNullException>(() => ClipHints.TempoMark(null!, "x"));
    }

    // ───────── テンポを変えたときの知らせ ─────────

    [Fact]
    public void U_CT_40_合わせていないクリップがあればテンポを変えたときに1回だけ知らせる_開き直したらまた知らせる()
    {
        AddClip();
        AddClip(120, "b.wav");
        int before = _env.Status.Messages.Count;
        Vm.Tempo = 100;
        Assert.Contains("合わせていない音声クリップが 1 個", _env.Status.Messages[^1]);
        Assert.Equal(before + 1, _env.Status.Messages.Count);
        Vm.Tempo = 90;
        Assert.Equal(before + 1, _env.Status.Messages.Count);

        // 開き直した曲：変化点の削除でもまた 1 回知らせる
        SequencerProject p = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(Vm.Document.Project));
        p.TempoChanges.Add(new TempoChange(1920, 90));
        Vm.Document.Load(p, null);
        Assert.True(Vm.TimeChanges.RemoveAt(1920));
        Assert.Contains("合わせていない音声クリップが 1 個", _env.Status.Messages[^1]);
    }

    [Fact]
    public void U_CT_41_全部合わせていれば知らせない()
    {
        AddClip(120);
        int before = _env.Status.Messages.Count;
        Vm.Tempo = 100;
        Assert.Equal(before, _env.Status.Messages.Count);
    }

    // ───────── 再生 ─────────

    [Fact]
    public void U_CT_42_裏で伸び縮みさせた音ができたら再生のデータを作り直す_閉じたあとは何もしない()
    {
        var queued = new List<Action>();
        Vm.ClipStretches.Runner = a =>
        {
            queued.Add(a);
            return Task.CompletedTask;
        };
        AudioClipRegion clip = AddClip(240);                // 元 240 BPM → 曲 120 BPM では 2 倍の長さ
        Assert.NotEmpty(queued);
        Assert.Equal(1, Vm.Player.Snapshot.Tracks[^1].Clips[0].Data.DurationSeconds, 3);
        foreach (Action a in queued.ToList())
        {
            a();
        }

        Assert.Equal(2, Vm.Player.Snapshot.Tracks[^1].Clips[0].Data.DurationSeconds, 2);

        // 閉じたあとにできたとき
        clip.SourceTempo = 200;
        queued.Clear();
        Vm.Tempo = 110;
        Assert.NotEmpty(queued);
        Vm.Dispose();
        foreach (Action a in queued.ToList())
        {
            a();
        }

        Assert.Equal(2, Vm.ClipStretches.Count);
    }

    // ───────── 素材ブラウザ・受け取り ─────────

    [Fact]
    public void U_CT_43_素材ブラウザのBPMが分かれば合わせて置く_分からなければ今までどおり()
    {
        using var module = new SequencerModule(_env.CreateContext());
        string a = AudioTrackTestData.WriteWav(_dir.File("loop 95.wav"), 1);
        Assert.True(module.LoadAsset(new AssetReference(AssetKind.Loop, "loop 95", a, Bpm: 95)));
        AudioClipRegion synced = module.Sequencer.Document.Project.Tracks[^1].Clips[0];
        Assert.Equal((95.0, true), (synced.SourceTempo!.Value, synced.FollowTempo));

        Assert.True(module.LoadAsset(new AssetReference(AssetKind.Loop, "loop", a)));
        AudioClipRegion plain = module.Sequencer.Document.Project.Tracks[^1].Clips[0];
        Assert.Equal((null, false), (plain.SourceTempo, plain.FollowTempo));
    }

    [Fact]
    public void U_CT_44_ほかのモードから受け取るトラックも元のテンポを引き継ぐ()
    {
        AudioTrackSource source = ImportedTrackConverter.ToAudioSource(new AudioTrackImport("x", "x.wav", 1, SourceTempo: 128), SequencerProject.Ppq);
        Assert.Equal(new AudioTrackSource("x", "x.wav", 480, 128), source);
        SequencerTrack track = SequencerViewModel.CreateAudioTrack(source with { SourceTempo = 999 }, 1);
        Assert.Equal((300.0, true), (track.Clips[0].SourceTempo!.Value, track.Clips[0].FollowTempo));
    }

    // ───────── クリップの編集（合わせるクリップは元のテンポの拍で長さが決まる） ─────────

    [Fact]
    public void U_CT_45_合わせるクリップの端とフェードは元のテンポで秒に直す()
    {
        AudioClipRegion clip = AddClip(240);                // 1 秒＝1920 ティック → 480～2400、x＝48～240
        Assert.Equal(2400, E.DisplayEndTick(clip));

        // 左端を 960 へ：使い始め 0.25 秒
        Assert.True(E.MouseDown(49, Body));
        E.MouseMove(X(960), Body);
        Assert.Equal(new AudioClipState(960, 0.25, 0.75, 0, 0, 0), E.Display(clip));
        E.CancelDrag();

        // 右端を 1440 へ：長さ 0.5 秒
        Assert.True(E.MouseDown(239, Body));
        Assert.Equal(ClipPart.TrimEnd, E.DraggingPart);
        E.MouseMove(X(1440), Body);
        Assert.Equal(0.5, E.Display(clip).DurationSeconds, 9);
        E.CancelDrag();

        // フェードイン 960 まで＝0.25 秒、フェードアウト 1920 から＝0.25 秒
        Assert.True(E.MouseDown(49, Band));
        E.MouseMove(X(960), Band);
        Assert.Equal(0.25, E.Display(clip).FadeInSeconds, 9);
        E.CancelDrag();
        Assert.True(E.MouseDown(239, Band));
        Assert.Equal(ClipPart.FadeOut, E.DraggingPart);
        E.MouseMove(X(1920), Band);
        Assert.Equal(0.25, E.Display(clip).FadeOutSeconds, 9);
        E.CancelDrag();
    }

    [Fact]
    public void U_CT_46_合わせるクリップを分けると後半も同じ設定()
    {
        AudioClipRegion clip = AddClip(240);
        Assert.True(E.SplitAt(1440));
        Assert.Equal(0.5, clip.DurationSeconds, 9);
        AudioClipRegion right = Vm.Document.SelectedTrack!.Clips.Single(c => !ReferenceEquals(c, clip));
        Assert.Equal((1440L, 0.5, 240.0, true), (right.StartTick, right.OffsetSeconds, right.SourceTempo!.Value, right.FollowTempo));

        var command = new SplitClipCommand(new SequencerTrack { Kind = TrackKind.Audio }, new AudioClipRegion("a.wav", 0, 1), 480, 0.5);
        Assert.Null(command.Right.SourceTempo);
    }
}
