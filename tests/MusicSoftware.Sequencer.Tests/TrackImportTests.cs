using MusicSoftware.Core.Services;
using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>ほかのモード（パート分離の採譜）からトラックを受け取る。</summary>
public sealed class TrackImportTests
{
    /// <summary>シーケンサーが受け取れない種類のトラック（今後増える種類の代わり）。</summary>
    private sealed record OtherImport(string Name) : ImportedTrack(Name)
    {
        public override TrackImportKind Kind => (TrackImportKind)99;
    }

    private static NoteTrackImport Notes(string name = "ベース", params ImportedNote[] notes) =>
        new(name, "シンセベース", false, notes.Length == 0 ? [new ImportedNote(0, 1, 40, 100)] : notes);

    // ───── 変換 ─────

    [Fact]
    public void 拍をティックにし_範囲外を端に寄せ_使えない音符は捨てて並べる()
    {
        var source = new NoteTrackImport(" ベース ", "シンセベース", false,
        [
            new ImportedNote(1.5, 0.25, 40, 100),
            new ImportedNote(0, 0.0001, -5, 0),  // 長さは最低 1 ティック、ノート 0、強さ 1
            new ImportedNote(0, 2, 200, 300),     // ノート 127、強さ 127
            new ImportedNote(-0.5, 1, 60, 100),   // 位置が負 → 捨てる
            new ImportedNote(2, 0, 60, 100),      // 長さ 0 → 捨てる
        ]);
        SequencerTrack track = ImportedTrackConverter.ToTrack(source, 480);
        Assert.Equal("ベース", track.Name);
        Assert.Equal("シンセベース", track.InstrumentPreset);
        Assert.False(track.IsDrum);
        Assert.Equal(
            [(0L, 1L, 0, 1), (0L, 960L, 127, 127), (720L, 120L, 40, 100)],
            track.Notes.Select(n => (n.StartTick, n.LengthTicks, n.Note, n.Velocity)));
    }

    [Theory]
    // ドラムか, 音色の希望, できあがる音色
    [InlineData(true, null, "（内蔵キット）")]
    [InlineData(true, "ドラム: ロック", "ドラム: ロック")]
    [InlineData(false, null, null)]
    [InlineData(false, "リード", "リード")]
    public void 音色の希望がないドラムは内蔵キットにする(bool isDrum, string? preset, string? expected)
    {
        SequencerTrack track = ImportedTrackConverter.ToTrack(new NoteTrackImport("D", preset, isDrum, []), 480);
        Assert.Equal(expected == "（内蔵キット）" ? DrumLibrary.DefaultKitPreset : expected, track.InstrumentPreset);
        Assert.Equal(isDrum, track.IsDrum);
    }

    [Theory]
    [InlineData(null, 0.8f)]   // 希望なし → トラックの既定
    [InlineData(0.35, 0.35f)]  // 範囲内 → そのまま
    [InlineData(1.5, 1f)]      // 上限を超える → 1
    [InlineData(-0.2, 0f)]     // 下限を下回る → 0
    public void 音量の希望があれば範囲に収めて使う(double? volume, float expected)
    {
        SequencerTrack track = ImportedTrackConverter.ToTrack(new NoteTrackImport("V", null, false, [], volume), 480);
        Assert.Equal(expected, track.Volume, 4);
    }

    [Fact]
    public void 名前が空なら既定の名前_引数の確認()
    {
        Assert.Equal("トラック", ImportedTrackConverter.ToTrack(new NoteTrackImport(" ", null, false, []), 480).Name);
        Assert.Throws<ArgumentNullException>(() => ImportedTrackConverter.ToTrack(null!, 480));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImportedTrackConverter.ToTrack(Notes(), 0));
        Assert.Throws<ArgumentNullException>(() => ImportedTrackConverter.IsEmpty(null!));
    }

    [Fact]
    public void 音符が1つもなければ空()
    {
        var project = new SequencerProject();
        Assert.True(ImportedTrackConverter.IsEmpty(project));
        project.Tracks.Add(new SequencerTrack());
        Assert.True(ImportedTrackConverter.IsEmpty(project));
        project.Tracks.Add(new SequencerTrack { Notes = { new NoteEvent { Note = 60, LengthTicks = 1 } } });
        Assert.False(ImportedTrackConverter.IsEmpty(project));
    }

    // ───── シーケンサーでの受け取り ─────

    [Fact]
    public void 空の曲なら受け取ったテンポにして_末尾に追加し_ひとつの操作で元に戻せる()
    {
        var env = new TestEnvironment();
        using var vm = new SequencerViewModel(env.CreateContext());
        int before = vm.Document.Project.Tracks.Count;
        double tempoBefore = vm.Tempo;

        TrackImportResult result = vm.ImportTracks(new TrackImportRequest("曲", 96, [Notes("ドラム"), Notes("ベース")]));

        Assert.Equal((2, 0), (result.Added, result.Skipped));
        Assert.True(result.Succeeded);
        Assert.Equal("2 個のトラックを追加しました（テンポ 96）。", result.Message);
        Assert.Equal([result.Message], env.Status.Messages);
        Assert.Equal(96, vm.Tempo);
        Assert.Equal(before + 2, vm.Document.Project.Tracks.Count);
        Assert.Equal(before, vm.Document.SelectedTrackIndex);
        Assert.Equal("トラックの取り込み（曲）", vm.Document.History.UndoName);

        Assert.True(vm.Undo());
        Assert.Equal(before, vm.Document.Project.Tracks.Count);
        Assert.Equal(tempoBefore, vm.Tempo);
        Assert.True(vm.Redo());
        Assert.Equal(before + 2, vm.Document.Project.Tracks.Count);
    }

    [Theory]
    // 今のテンポ, 受け取ったテンポ, 説明に元のテンポを書くか（0.5 より大きく違うとき）
    [InlineData(120.0, 96.0, true)]
    [InlineData(120.0, 120.4, false)]
    public void 音符がある曲ならテンポは変えず拍の位置で置く(double current, double requested, bool mentionsTempo)
    {
        var env = new TestEnvironment();
        using var vm = new SequencerViewModel(env.CreateContext());
        vm.Tempo = current;
        vm.Document.Project.Tracks[0].Notes.Add(new NoteEvent { Note = 60, LengthTicks = 10 });

        TrackImportResult result = vm.ImportTracks(new TrackImportRequest("曲", requested, [Notes()]));

        Assert.Equal(current, vm.Tempo);
        Assert.Equal(mentionsTempo, result.Message.Contains("元のテンポ"));
        Assert.StartsWith("1 個のトラックを追加しました", result.Message);
    }

    [Fact]
    public void 上限を超えた分と受け取れない種類は追加せず数える()
    {
        var env = new TestEnvironment();
        using var vm = new SequencerViewModel(env.CreateContext());
        SequencerProject project = vm.Document.Project;
        while (project.Tracks.Count < SequencerProject.MaxTracks - 1)
        {
            Assert.True(vm.AddTrack());
        }

        TrackImportResult result = vm.ImportTracks(new TrackImportRequest("曲", 120,
            [Notes("A"), Notes("B"), new OtherImport("ほか")]));

        Assert.Equal((1, 2), (result.Added, result.Skipped));
        Assert.Equal(SequencerProject.MaxTracks, project.Tracks.Count);
        Assert.Equal("A", project.Tracks[^1].Name);
        Assert.Contains("上限 32 個を超えた 1 個は追加していません。", result.Message);
        Assert.Contains("受け取れない種類の 1 個は追加していません。", result.Message);
    }

    [Theory]
    // トラックがいっぱいか, 渡すもの（n=音符 a=見つからない音声 x=受け取れない種類）, 説明
    [InlineData(true, "n", "トラックは 32 個までのため追加できません。")]
    [InlineData(false, "a", "ファイルが見つかりません：a.wav")]
    [InlineData(false, "x", "シーケンサーが受け取れる種類のトラックがありません。")]
    [InlineData(false, "", "シーケンサーが受け取れる種類のトラックがありません。")]
    [InlineData(true, "a", "トラックは 32 個までのため追加できません。")]
    [InlineData(true, "x", "シーケンサーが受け取れる種類のトラックがありません。")]
    public void 何も追加できなければ理由を返す(bool full, string kinds, string message)
    {
        var env = new TestEnvironment();
        using var vm = new SequencerViewModel(env.CreateContext());
        while (full && vm.Document.Project.Tracks.Count < SequencerProject.MaxTracks)
        {
            vm.AddTrack();
        }

        int count = vm.Document.Project.Tracks.Count;
        var tracks = kinds.Select(k => k switch
        {
            'n' => (ImportedTrack)Notes(),
            'a' => new AudioTrackImport("音声", "a.wav"),
            _ => new OtherImport("ほか"),
        }).ToList();
        TrackImportResult result = vm.ImportTracks(new TrackImportRequest("曲", 120, tracks));

        Assert.False(result.Succeeded);
        Assert.Equal((0, tracks.Count, message), (result.Added, result.Skipped, result.Message));
        Assert.Equal(count, vm.Document.Project.Tracks.Count);
        Assert.Equal([message], env.Status.Messages);
        Assert.Throws<ArgumentNullException>(() => vm.ImportTracks(null!));
    }

    [Fact]
    public void モードの窓口から受け取れる_音符と音声のトラック()
    {
        var env = new TestEnvironment();
        using var module = new SequencerModule(env.CreateContext());
        ITrackImportSink sink = module;
        Assert.True(sink.CanImport(TrackImportKind.Notes));
        Assert.True(sink.CanImport(TrackImportKind.Audio));
        Assert.False(sink.CanImport((TrackImportKind)99));
        Assert.True(sink.Import(new TrackImportRequest("曲", 120, [Notes()])).Succeeded);
    }
}
