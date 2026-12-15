using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.Services;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Tests.Separation.Transcription;

public sealed class StemTrackConverterTests
{
    private static readonly FakeNoteModel SharedModel = new();

    private static TranscriptionServices Services(float[] audio, Action<string, int>? onRead = null, FakeNoteModel? model = null) => new()
    {
        OpenNoteModel = () => model ?? new FakeNoteModel(),
        ReadMono = (path, rate, _) =>
        {
            onRead?.Invoke(path, rate);
            return audio;
        },
    };

    [Fact]
    public void 最初から入っている方法と_パートごとの既定()
    {
        var registry = StemTrackConverterRegistry.CreateDefault(Services([]));
        Assert.Equal(["drum-notes", "bass-notes", "keys-notes", "melody-notes", "guitar-notes", "piano-notes", "audio"], registry.All.Select(c => c.Id));

        // 音声トラックを受け取れない受け取り先なら「音声のまま」は出ない
        Func<TrackImportKind, bool> notesOnly = k => k == TrackImportKind.Notes;
        Assert.Equal("drum-notes", registry.ForStem(StemKind.Drums, notesOnly)[0].Id);
        Assert.Equal("bass-notes", registry.ForStem(StemKind.Bass, notesOnly)[0].Id);
        Assert.Equal("keys-notes", registry.ForStem(StemKind.Other, notesOnly)[0].Id);
        Assert.Equal("melody-notes", registry.ForStem(StemKind.Vocals, notesOnly)[0].Id);
        Assert.Equal("guitar-notes", registry.ForStem(StemKind.Guitar, notesOnly)[0].Id);
        Assert.Equal("piano-notes", registry.ForStem(StemKind.Piano, notesOnly)[0].Id);
        Assert.DoesNotContain(registry.ForStem(StemKind.Vocals, notesOnly), c => c.Id == "audio");
        // 音声トラックを受け取れるなら、ボーカルは声のまま（音声）が先頭で、次にメロディ
        Assert.Equal(["audio", "melody-notes", "drum-notes", "bass-notes", "keys-notes", "guitar-notes", "piano-notes"], registry.ForStem(StemKind.Vocals, _ => true).Select(c => c.Id));
        // ほかのパートでは音声のままは既定ではなく、登録順の最後
        Assert.Equal(["bass-notes", "drum-notes", "keys-notes", "melody-notes", "guitar-notes", "piano-notes", "audio"], registry.ForStem(StemKind.Bass, _ => true).Select(c => c.Id));
        Assert.Equal(["piano-notes", "drum-notes", "bass-notes", "keys-notes", "melody-notes", "guitar-notes", "audio"], registry.ForStem(StemKind.Piano, _ => true).Select(c => c.Id));
        Assert.Empty(registry.ForStem(StemKind.Vocals, _ => false));

        Assert.Equal("audio", registry.Find("audio")!.Id);
        Assert.Null(registry.Find("なし"));
        Assert.Null(registry.Find(null));
    }

    [Fact]
    public void 既定が複数あれば後から登録した方を先にし_既定でないものは登録順()
    {
        // 判定: 既定か（真・偽）× 受け取れるか（真・偽）。既定どうし・既定でないものどうしの並び
        var registry = new StemTrackConverterRegistry()
            .Register(new FakeConverter("a"))
            .Register(new FakeConverter("first", defaultFor: StemKind.Vocals))
            .Register(new FakeConverter("b"))
            .Register(new FakeConverter("later", TrackImportKind.Audio, StemKind.Vocals));

        Assert.Equal(["later", "first", "a", "b"], registry.ForStem(StemKind.Vocals, _ => true).Select(c => c.Id));
        // 後の既定を受け取れなければ前の既定が先頭
        Assert.Equal(["first", "a", "b"], registry.ForStem(StemKind.Vocals, k => k == TrackImportKind.Notes).Select(c => c.Id));
        // 既定がないパートは登録順のまま
        Assert.Equal(["a", "first", "b", "later"], registry.ForStem(StemKind.Bass, _ => true).Select(c => c.Id));
    }

    [Fact]
    public void 足す拍数をすべての変換方法で使い_強弱はパートの中の比()
    {
        var audio = Enumerable.Repeat(1f, 22050 * 2).ToArray();
        var pitched = new PitchedStemConverter(PitchedProfile.BuiltIn[1], Services(audio));
        var plain = (NoteTrackImport)pitched.Convert(new StemConversionRequest(StemKind.Other, "o.wav", 120, 0), null, CancellationToken.None);
        var shifted = (NoteTrackImport)pitched.Convert(new StemConversionRequest(StemKind.Other, "o.wav", 120, 0, 0.5), null, CancellationToken.None);
        Assert.Equal(plain.Notes[0].StartBeat + 0.5, shifted.Notes[0].StartBeat, 9);
        // いちばん強い音は 127
        Assert.Equal(127, plain.Notes.Max(n => n.Velocity));

        var (drums, _) = DrumSynth.EightBeat(120, 1);
        var drum = new DrumStemConverter(Services(drums));
        var d0 = (NoteTrackImport)drum.Convert(new StemConversionRequest(StemKind.Drums, "d.wav", 120, 0.25), null, CancellationToken.None);
        var d1 = (NoteTrackImport)drum.Convert(new StemConversionRequest(StemKind.Drums, "d.wav", 120, 0.25, 0.5), null, CancellationToken.None);
        Assert.Equal(d0.Notes[0].StartBeat + 0.5, d1.Notes[0].StartBeat, 9);

        var track = (AudioTrackImport)new AudioStemConverter().Convert(new StemConversionRequest(StemKind.Vocals, "v.wav", 120, 0.25, 0.75), null, CancellationToken.None);
        Assert.Equal(0.75, track.StartBeat);
    }

    [Fact]
    public void 同じIdは登録できない_引数の確認()
    {
        var registry = new StemTrackConverterRegistry().Register(new FakeConverter("a"));
        Assert.Throws<ArgumentException>(() => registry.Register(new FakeConverter("a")));
        Assert.Throws<ArgumentNullException>(() => registry.Register(null!));
        Assert.Throws<ArgumentNullException>(() => registry.ForStem(StemKind.Bass, null!));
        Assert.Throws<ArgumentNullException>(() => StemTrackConverterRegistry.CreateDefault(null!));
        Assert.Throws<ArgumentNullException>(() => StemTrackNames.For(StemKind.Bass, null!));
        Assert.Throws<ArgumentNullException>(() => new PitchedStemConverter(null!, Services([])));
        Assert.Throws<ArgumentNullException>(() => new PitchedStemConverter(PitchedProfile.BuiltIn[0], null!));
        Assert.Throws<ArgumentNullException>(() => new DrumStemConverter(null!));
    }

    [Fact]
    public void 音程のあるパートを採譜する_単音にしない設定()
    {
        string? readPath = null;
        int readRate = 0;
        var model = new FakeNoteModel();
        var audio = Enumerable.Repeat(1f, 22050 * 2).ToArray();
        var converter = new PitchedStemConverter(PitchedProfile.BuiltIn[1], Services(audio, (p, r) => (readPath, readRate) = (p, r), model));
        Assert.Equal(("keys-notes", "鍵盤（MIDI・和音）", "鍵盤", TrackImportKind.Notes, true),
            (converter.Id, converter.DisplayName, converter.ShortName, converter.OutputKind, converter.UsesAi));
        Assert.True(converter.IsDefaultFor(StemKind.Other));
        Assert.False(converter.IsDefaultFor(StemKind.Bass));

        var reports = new List<double>();
        var track = Assert.IsType<NoteTrackImport>(converter.Convert(
            new StemConversionRequest(StemKind.Other, "other.wav", 120, 0), new BasicPitchReferenceTests.SyncProgress(reports.Add), CancellationToken.None));
        Assert.Equal(("other.wav", BasicPitch.SampleRate), (readPath, readRate));
        Assert.True(model.Disposed);
        Assert.NotEmpty(reports);
        Assert.Equal("その他（鍵盤）", track.Name);
        Assert.Equal("プラック", track.InstrumentPreset);
        Assert.False(track.IsDrum);
        Assert.All(track.Notes, n => Assert.Equal(60, n.Note));
        Assert.Equal(BeatPlacement.ToBeats(BasicPitch.FrameToSeconds(5), 120), track.Notes[0].StartBeat, 6);
    }

    [Fact]
    public void 単音の設定では重なりを削り_音域の外は使わない()
    {
        var audio = Enumerable.Repeat(1f, 22050 * 2).ToArray();
        // ベース（28～67）に、範囲外の 108 だけを鳴らすモデル → 何も残らない
        var converter = new PitchedStemConverter(PitchedProfile.BuiltIn[0], Services(audio, model: new FakeNoteModel { Pitch = 87 }));
        var track = (NoteTrackImport)converter.Convert(new StemConversionRequest(StemKind.Bass, "b.wav", 120, 0.25), null, CancellationToken.None);
        Assert.Empty(track.Notes);
        Assert.Equal("シンセベース", track.InstrumentPreset);

        // 範囲内なら単音にしてグリッドに揃える
        converter = new PitchedStemConverter(PitchedProfile.BuiltIn[0], Services(audio, model: new FakeNoteModel { Pitch = 19 }));
        track = (NoteTrackImport)converter.Convert(new StemConversionRequest(StemKind.Bass, "b.wav", 120, 0.25), null, CancellationToken.None);
        Assert.NotEmpty(track.Notes);
        Assert.All(track.Notes, n => Assert.Equal(0, n.StartBeat % 0.25, 9));
        Assert.Throws<ArgumentNullException>(() => converter.Convert(null!, null, CancellationToken.None));
    }

    [Fact]
    public void ドラムをキック_スネア_ハイハットの音符にする()
    {
        var (audio, expected) = DrumSynth.EightBeat(120, 2);
        int readRate = 0;
        var converter = new DrumStemConverter(Services(audio, (_, r) => readRate = r));
        Assert.Equal(("drum-notes", "ドラム", TrackImportKind.Notes, false), (converter.Id, converter.ShortName, converter.OutputKind, converter.UsesAi));
        Assert.True(converter.IsDefaultFor(StemKind.Drums));
        Assert.False(converter.IsDefaultFor(StemKind.Bass));
        Assert.NotEmpty(converter.DisplayName);

        var reports = new List<double>();
        var track = (NoteTrackImport)converter.Convert(
            new StemConversionRequest(StemKind.Drums, "d.wav", 120, 0.25), new BasicPitchReferenceTests.SyncProgress(reports.Add), CancellationToken.None);
        Assert.Equal(DrumStemConverter.SampleRate, readRate);
        Assert.Equal([1.0], reports);
        Assert.True(track.IsDrum);
        Assert.Null(track.InstrumentPreset);
        Assert.Equal("ドラム（ドラム）", track.Name);
        Assert.Equal(expected.Count, track.Notes.Count);
        // 120 BPM で 0.25 秒＝0.5 拍。16分に揃えるので 0.5 拍ちょうど
        Assert.Contains(track.Notes, n => n.Note == 36 && n.StartBeat == 0.5);
        Assert.All(track.Notes, n => Assert.Equal(DrumStemConverter.HitLengthBeats, n.LengthBeats));
        Assert.All(track.Notes, n => Assert.InRange(n.Velocity, 38, 127));
    }

    [Fact]
    public void ドラムは揃えた結果同じ位置に重なった同じ音を1つにする_揃えない設定もできる()
    {
        var audio = new float[DrumSynth.SampleRate * 2];
        DrumSynth.Kick(audio, 0.55);
        DrumSynth.Kick(audio, 0.7, 0.5f); // 1.1 拍と 1.4 拍。1拍に揃えるとどちらも 1 拍
        var converter = new DrumStemConverter(Services(audio));
        var snapped = (NoteTrackImport)converter.Convert(new StemConversionRequest(StemKind.Drums, "d.wav", 120, 1), null, CancellationToken.None);
        ImportedNote kick = Assert.Single(snapped.Notes);
        var raw = (NoteTrackImport)converter.Convert(new StemConversionRequest(StemKind.Drums, "d.wav", 120, 0), null, CancellationToken.None);
        Assert.Equal(2, raw.Notes.Count);
        Assert.Equal(raw.Notes.Max(n => n.Velocity), kick.Velocity);
        Assert.Throws<ArgumentNullException>(() => converter.Convert(null!, null, CancellationToken.None));
    }

    [Fact]
    public void 音声のままは_WAVをそのまま渡す()
    {
        var converter = new AudioStemConverter();
        Assert.Equal(("audio", "音声のまま", "音声", TrackImportKind.Audio, false), (converter.Id, converter.DisplayName, converter.ShortName, converter.OutputKind, converter.UsesAi));
        Assert.True(converter.IsDefaultFor(StemKind.Vocals));
        Assert.False(converter.IsDefaultFor(StemKind.Drums));
        Assert.False(converter.IsDefaultFor(StemKind.Other));
        var reports = new List<double>();
        var track = Assert.IsType<AudioTrackImport>(converter.Convert(
            new StemConversionRequest(StemKind.Vocals, "v.wav", 120, 0), new BasicPitchReferenceTests.SyncProgress(reports.Add), CancellationToken.None));
        Assert.Equal(new AudioTrackImport("ボーカル（音声）", "v.wav", 0), track);
        Assert.Equal(TrackImportKind.Audio, track.Kind);
        Assert.Equal([1.0], reports);
        Assert.Throws<ArgumentNullException>(() => converter.Convert(null!, null, CancellationToken.None));
    }

    [Fact]
    public void 既定の読み込みは本物の_WAV_を読む()
    {
        var services = new TranscriptionServices { OpenNoteModel = () => SharedModel };
        string path = Path.Combine(Path.GetTempPath(), $"svc-{Guid.NewGuid():N}.wav");
        File.WriteAllBytes(path, SeparationFixture.MakeWav([0.5f, 0.5f], 22050, 2));
        try
        {
            Assert.Equal([0.5f], services.ReadMono(path, 22050, CancellationToken.None));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
