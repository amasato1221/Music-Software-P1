using MusicSoftware.Audio.Separation;
using MusicSoftware.Audio.SoundFonts;
using MusicSoftware.Core.Services;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Tests.Separation.Transcription;

/// <summary>生楽器の音源（GM の音色）を使うかどうかの選び方と、.mid の音色番号。</summary>
public sealed class GmPresetChoiceTests
{
    private static TranscriptionServices Services(float[] audio, Func<string, bool>? available) => available is null
        ? new() { ReadMono = (_, _, _) => audio, OpenNoteModel = () => new FakeNoteModel { Pitch = 19 } }
        : new() { ReadMono = (_, _, _) => audio, OpenNoteModel = () => new FakeNoteModel { Pitch = 19 }, IsPresetAvailable = available };

    [Fact]
    public void 最初から入っている設定の_GMの音色番号()
    {
        Assert.Equal([33, 0, 52, 27, 0], PitchedProfile.BuiltIn.Select(p => p.GmProgram));
        Assert.Equal(
            ["GM: エレキベース(指)", "GM: アコースティックピアノ", "GM: コーラス(アー)", "GM: クリーンギター", "GM: アコースティックピアノ"],
            PitchedProfile.BuiltIn.Select(p => p.GmPreset));
        Assert.Equal([StemKind.Bass, StemKind.Other, StemKind.Vocals, StemKind.Guitar, StemKind.Piano], PitchedProfile.BuiltIn.Select(p => p.DefaultStem));
        Assert.Equal("GMドラム: スタンダード", DrumStemConverter.GmDrumKit);
    }

    [Theory]
    [InlineData(true, "GM: エレキベース(指)")]
    [InlineData(false, "シンセベース")]
    public void 音源で鳴らせればGM_だめなら内蔵の音色(bool available, string expected)
    {
        string? asked = null;
        Assert.Equal(expected, PitchedProfile.BuiltIn[0].ChoosePreset(name => { asked = name; return available; }));
        Assert.Equal("GM: エレキベース(指)", asked);
        Assert.Throws<ArgumentNullException>(() => PitchedProfile.BuiltIn[0].ChoosePreset(null!));
    }

    [Fact]
    public void 既定の部品では音源を使わない()
    {
        var services = new TranscriptionServices { OpenNoteModel = () => new FakeNoteModel() };
        Assert.False(services.IsPresetAvailable("GM: アコースティックピアノ"));
    }

    [Fact]
    public void 変換すると_鳴らせる音色名をトラックに付ける()
    {
        var audio = Enumerable.Repeat(1f, 22050 * 2).ToArray();
        var request = new StemConversionRequest(StemKind.Bass, "b.wav", 120, 0.25);

        var withGm = new PitchedStemConverter(PitchedProfile.BuiltIn[0], Services(audio, GmPresets.IsGmPreset));
        Assert.Equal("GM: エレキベース(指)", ((NoteTrackImport)withGm.Convert(request, null, CancellationToken.None)).InstrumentPreset);
        var without = new PitchedStemConverter(PitchedProfile.BuiltIn[0], Services(audio, null));
        Assert.Equal("シンセベース", ((NoteTrackImport)without.Convert(request, null, CancellationToken.None)).InstrumentPreset);

        var (drums, _) = DrumSynth.EightBeat(120, 1);
        var drumRequest = new StemConversionRequest(StemKind.Drums, "d.wav", 120, 0.25);
        var drumTrack = (NoteTrackImport)new DrumStemConverter(Services(drums, GmPresets.IsGmPreset)).Convert(drumRequest, null, CancellationToken.None);
        Assert.Equal("GMドラム: スタンダード", drumTrack.InstrumentPreset);
        Assert.True(drumTrack.IsDrum);
        drumTrack = (NoteTrackImport)new DrumStemConverter(Services(drums, _ => false)).Convert(drumRequest, null, CancellationToken.None);
        Assert.Null(drumTrack.InstrumentPreset);
    }

    [Theory]
    [InlineData("GM: エレキベース(指)", 33)]       // GM の楽器 → その番号
    [InlineData("GM: アコースティックピアノ", 0)]
    [InlineData("GMドラム: スタンダード", null)]   // GM のドラムキット → 書かない
    [InlineData("シンセベース", 33)]               // 内蔵の音色に戻したとき → 設定の番号
    [InlineData("プラック", 0)]
    [InlineData("リード", 52)]
    [InlineData("パッド", null)]                   // どちらでもない
    [InlineData(null, null)]
    public void 音色名からGMの音色番号を求める(string? preset, int? expected)
    {
        Assert.Equal(expected, PitchedProfile.GmProgramFor(preset));
    }

    [Theory]
    [InlineData("GM: エレキベース(指)", false, new byte[] { 0x00, 0xC0, 33 })]
    [InlineData("リード", false, new byte[] { 0x00, 0xC0, 52 })]
    [InlineData("パッド", false, new byte[0])]
    [InlineData("GM: エレキベース(指)", true, new byte[0])]   // ドラムには書かない（判定の短絡）
    public void MIDIには音色番号を名前の直後に書く(string preset, bool isDrum, byte[] expected)
    {
        byte[] bytes = StandardMidiWriter.TrackBytes(new NoteTrackImport("A", preset, isDrum, []), 0);
        // 名前のメタイベント（00 FF 03 01 'A'）の直後
        byte[] afterName = bytes[5..^4];
        Assert.Equal(expected, afterName);
    }

    [Fact]
    public void MIDIの音色番号は_そのトラックのチャンネルに書く()
    {
        var stream = new MemoryStream();
        StandardMidiWriter.Write(stream, 120,
        [
            new NoteTrackImport("A", "GM: アコースティックピアノ", false, []),
            new NoteTrackImport("B", "GM: エレキベース(指)", false, []),
        ]);
        byte[] bytes = stream.ToArray();
        Assert.Contains(Find(bytes, [0x00, 0xC0, 0]), i => i >= 0);
        Assert.Contains(Find(bytes, [0x00, 0xC1, 33]), i => i >= 0);
    }

    private static IEnumerable<int> Find(byte[] data, byte[] pattern)
    {
        for (int i = 0; i + pattern.Length <= data.Length; i++)
        {
            if (data.AsSpan(i, pattern.Length).SequenceEqual(pattern))
            {
                yield return i;
            }
        }
    }
}
