using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using NAudio.Midi;
using NoteEvent = MusicSoftware.Sequencer.Model.NoteEvent;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>MidiFileConverter（標準 MIDI ファイルの読み書き）のテスト。</summary>
public class MidiFileConverterTests
{
    private static MemoryStream Write(MidiEventCollection c)
    {
        c.PrepareForExport();
        var ms = new MemoryStream();
        MidiFile.Export(ms, c);
        return new MemoryStream(ms.ToArray());
    }

    private static void AddNote(MidiEventCollection c, int track, long start, int channel, int note, int velocity, int length)
    {
        var on = new NoteOnEvent(start, channel, note, velocity, length);
        c.AddEvent(on, track);
        c.AddEvent(on.OffEvent!, track);
    }

    private static void End(MidiEventCollection c, int track, long time) => c.AddEvent(new MetaEvent(MetaEventType.EndTrack, 0, time), track);

    [Fact]
    public void 保存して読み込むと同じ内容()
    {
        var p = new SequencerProject { Tempo = 90, Numerator = 3, Denominator = 8 };
        p.Tracks.Add(new SequencerTrack { Name = "ピアノ", Volume = 1f, Pan = 0f });
        p.Tracks.Add(new SequencerTrack { Name = "ドラム", IsDrum = true });
        p.Tracks[0].Notes.Add(new NoteEvent(960, 240, 64, 90));
        p.Tracks[0].Notes.Add(new NoteEvent(0, 480, 60, 100));
        p.Tracks[1].Notes.Add(new NoteEvent(0, 120, 36, 127));

        var ms = new MemoryStream();
        MidiFileConverter.Export(p, ms);
        MidiImportResult r = MidiFileConverter.Import(new MemoryStream(ms.ToArray()));
        SequencerProject q = r.Project;

        Assert.Equal(0, r.SkippedTracks);
        Assert.Equal(90, q.Tempo);
        Assert.Equal(3, q.Numerator);
        Assert.Equal(8, q.Denominator);
        Assert.Equal(2, q.Tracks.Count);
        Assert.Equal("ピアノ", q.Tracks[0].Name);
        Assert.False(q.Tracks[0].IsDrum);
        Assert.Equal(1f, q.Tracks[0].Volume);
        Assert.Equal(0f, q.Tracks[0].Pan);
        Assert.Equal(new[] { (0L, 480L, 60, 100), (960L, 240L, 64, 90) }, q.Tracks[0].Notes.Select(n => (n.StartTick, n.LengthTicks, n.Note, n.Velocity)));
        Assert.True(q.Tracks[1].IsDrum);
        Assert.Equal("ドラム", q.Tracks[1].Name);
    }

    [Fact]
    public void 保存_ドラム以外のチャンネルは10を飛ばして順に割り当てる()
    {
        var p = new SequencerProject();
        for (int i = 0; i < 16; i++)
        {
            p.Tracks.Add(new SequencerTrack { Name = $"T{i}" });
            p.Tracks[i].Notes.Add(new NoteEvent(0, 10, 60, 100));
        }

        var ms = new MemoryStream();
        MidiFileConverter.Export(p, ms);
        var file = new MidiFile(new MemoryStream(ms.ToArray()), false);
        Assert.Equal(1, file.FileFormat);
        Assert.Equal(17, file.Tracks);
        int[] channels = Enumerable.Range(1, 16).Select(t => file.Events[t].OfType<NoteOnEvent>().First().Channel).ToArray();
        Assert.DoesNotContain(10, channels);
        Assert.Equal(1, channels[15]);
    }

    [Fact]
    public void 保存_上限のトラック数でもチャンネルは1から16の範囲で順に使い回す()
    {
        // MIDI のチャンネルは 16 しかないため、ドラム以外が 15 本を超えると先頭から共有する（Issue #117）
        var p = new SequencerProject();
        for (int i = 0; i < SequencerProject.MaxTracks; i++)
        {
            p.Tracks.Add(new SequencerTrack { Name = $"T{i}", IsDrum = i == 0 });
            p.Tracks[i].Notes.Add(new NoteEvent(0, 10, 60, 100));
        }

        var ms = new MemoryStream();
        MidiFileConverter.Export(p, ms);
        var file = new MidiFile(new MemoryStream(ms.ToArray()), false);
        Assert.Equal(SequencerProject.MaxTracks + 1, file.Tracks);
        int[] channels = Enumerable.Range(1, SequencerProject.MaxTracks).Select(t => file.Events[t].OfType<NoteOnEvent>().First().Channel).ToArray();
        Assert.Equal(MidiFileConverter.DrumChannel, channels[0]);
        Assert.All(channels, ch => Assert.InRange(ch, 1, 16));
        Assert.DoesNotContain(MidiFileConverter.DrumChannel, channels.Skip(1));
        Assert.Equal(channels[1], channels[16]); // 16 本目のドラム以外（ドラム以外の 16 本目）で先頭のチャンネルに戻る
    }

    // GM 音色の音色番号（プログラムチェンジ）の書き出し。
    // 条件: A=GM の音色名か、B=GM のドラムキットか、C=トラックのドラムの印（IsDrum）
    // ドラムのチャンネル = C || (A && B)、音色番号を書く = A && (B == ドラムのチャンネル)
    [Theory]
    [InlineData("GM: エレキベース(指)", false, 1, 33)]      // A=T B=F C=F → 楽器のチャンネルに番号を書く
    [InlineData("GM: エレキベース(指)", true, 10, null)]    // A=T B=F C=T → ドラムのチャンネル、楽器の番号は書かない
    [InlineData("GMドラム: ジャズ", false, 10, 32)]         // A=T B=T C=F → ドラムのチャンネルにキット番号
    [InlineData("GMドラム: ジャズ", true, 10, 32)]          // A=T B=T C=T → 同上
    [InlineData("シンセベース", false, 1, null)]              // A=F C=F → 番号を書かない
    [InlineData("ドラム: スタンダード", true, 10, null)]     // A=F C=T → 内蔵ドラムは番号を書かない
    [InlineData(null, false, 1, null)]                        // 音色なし
    public void 保存_GM音色は音色番号を書く(string? preset, bool isDrum, int channel, int? patch)
    {
        var p = new SequencerProject();
        p.Tracks.Add(new SequencerTrack { Name = "T", InstrumentPreset = preset, IsDrum = isDrum });
        p.Tracks[0].Notes.Add(new NoteEvent(0, 10, 36, 100));

        var ms = new MemoryStream();
        MidiFileConverter.Export(p, ms);
        var file = new MidiFile(new MemoryStream(ms.ToArray()), false);
        Assert.Equal(channel, file.Events[1].OfType<NoteOnEvent>().First().Channel);
        PatchChangeEvent[] patches = file.Events[1].OfType<PatchChangeEvent>().ToArray();
        if (patch is null)
        {
            Assert.Empty(patches);
        }
        else
        {
            PatchChangeEvent change = Assert.Single(patches);
            Assert.Equal(patch.Value, change.Patch);
            Assert.Equal(channel, change.Channel);
            Assert.Equal(0, change.AbsoluteTime);
        }
    }

    [Fact]
    public void 保存_GMドラムキットのトラックは楽器のチャンネルを使わない()
    {
        var p = new SequencerProject();
        p.Tracks.Add(new SequencerTrack { Name = "ドラム", InstrumentPreset = "GMドラム: スタンダード" });
        p.Tracks.Add(new SequencerTrack { Name = "ピアノ", InstrumentPreset = "GM: アコースティックピアノ" });
        foreach (SequencerTrack t in p.Tracks)
        {
            t.Notes.Add(new NoteEvent(0, 10, 60, 100));
        }

        var ms = new MemoryStream();
        MidiFileConverter.Export(p, ms);
        var file = new MidiFile(new MemoryStream(ms.ToArray()), false);
        Assert.Equal(10, file.Events[1].OfType<NoteOnEvent>().First().Channel);
        Assert.Equal(1, file.Events[2].OfType<NoteOnEvent>().First().Channel);
    }

    [Fact]
    public void 読み込み_Type0をチャンネルごとに分け_チャンネル10はドラム()
    {
        var c = new MidiEventCollection(0, 96);
        c.AddTrack();
        AddNote(c, 0, 0, 1, 60, 100, 96);
        AddNote(c, 0, 48, 10, 36, 80, 24);
        c.AddEvent(new ControlChangeEvent(0, 10, MidiController.MainVolume, 64), 0);
        c.AddEvent(new ControlChangeEvent(0, 10, MidiController.Pan, 127), 0);
        End(c, 0, 200);
        SequencerProject p = MidiFileConverter.Import(Write(c)).Project;

        Assert.Equal(120, p.Tempo);
        Assert.Equal(2, p.Tracks.Count);
        Assert.Equal("トラック 1", p.Tracks[0].Name);
        Assert.Equal((0L, 480L), (p.Tracks[0].Notes[0].StartTick, p.Tracks[0].Notes[0].LengthTicks));
        Assert.True(p.Tracks[1].IsDrum);
        Assert.Equal("ドラム", p.Tracks[1].Name);
        Assert.Equal((240L, 120L), (p.Tracks[1].Notes[0].StartTick, p.Tracks[1].Notes[0].LengthTicks));
        Assert.Equal(64 / 127f, p.Tracks[1].Volume);
        Assert.Equal(1f, p.Tracks[1].Pan);
        Assert.Equal(0.8f, p.Tracks[0].Volume);
    }

    [Fact]
    public void 読み込み_ノートがなければ空のトラック1つ_範囲外のテンポは丸める()
    {
        var c = new MidiEventCollection(1, 480);
        c.AddTrack();
        c.AddEvent(new TempoEvent(60_000_000 / 1000, 0), 0);
        c.AddEvent(new TimeSignatureEvent(0, 5, 0, 24, 8), 0);
        End(c, 0, 0);
        SequencerProject p = MidiFileConverter.Import(Write(c)).Project;
        Assert.Single(p.Tracks);
        Assert.Empty(p.Tracks[0].Notes);
        Assert.Equal(300, p.Tempo);
        Assert.Equal(5, p.Numerator);

        // 分母 1（2の0乗）は対応外なので 4
        Assert.Equal(4, p.Denominator);
    }

    [Fact]
    public void 読み込み_上限のトラック数を超えた分は読まない()
    {
        var c = new MidiEventCollection(1, 480);
        c.AddTrack();
        End(c, 0, 10);
        for (int t = 1; t <= SequencerProject.MaxTracks + 2; t++)
        {
            c.AddTrack();
            AddNote(c, t, 0, 1, 60, 100, 10);
            End(c, t, 10);
        }

        MidiImportResult r = MidiFileConverter.Import(Write(c));
        Assert.Equal(SequencerProject.MaxTracks, r.Project.Tracks.Count);
        Assert.Equal(2, r.SkippedTracks);
    }

    [Fact]
    public void 読み込み_上限ちょうどならすべて読む()
    {
        var c = new MidiEventCollection(1, 480);
        c.AddTrack();
        End(c, 0, 10);
        for (int t = 1; t <= SequencerProject.MaxTracks; t++)
        {
            c.AddTrack();
            AddNote(c, t, 0, 1, 60, 100, 10);
            End(c, t, 10);
        }

        MidiImportResult r = MidiFileConverter.Import(Write(c));
        Assert.Equal(SequencerProject.MaxTracks, r.Project.Tracks.Count);
        Assert.Equal(0, r.SkippedTracks);
    }

    [Fact]
    public void 読み込み_ノートオフがないノートは4分音符の長さ()
    {
        // ノートオフのないノートオン（手で組み立てる）
        byte[] bytes =
        {
            0x4D, 0x54, 0x68, 0x64, 0, 0, 0, 6, 0, 0, 0, 1, 0x01, 0xE0,
            0x4D, 0x54, 0x72, 0x6B, 0, 0, 0, 8,
            0x00, 0x90, 60, 100,
            0x00, 0xFF, 0x2F, 0x00,
        };
        SequencerProject p = MidiFileConverter.Import(new MemoryStream(bytes)).Project;
        Assert.Equal(480, p.Tracks[0].Notes[0].LengthTicks);
    }

    [Fact]
    public void 読み込み_強さ0のノートオンはノートオフとして扱う()
    {
        // ノートオン（強さ100）→ 480 後にノートオン（強さ0）
        byte[] bytes =
        {
            0x4D, 0x54, 0x68, 0x64, 0, 0, 0, 6, 0, 0, 0, 1, 0x01, 0xE0,
            0x4D, 0x54, 0x72, 0x6B, 0, 0, 0, 13,
            0x00, 0x90, 60, 100,
            0x83, 0x60, 0x90, 60, 0,
            0x00, 0xFF, 0x2F, 0x00,
        };
        SequencerProject p = MidiFileConverter.Import(new MemoryStream(bytes)).Project;
        NoteEvent n = Assert.Single(p.Tracks[0].Notes);
        Assert.Equal(480, n.LengthTicks);
    }

    [Fact]
    public void 読み込み_Type2は対応外()
    {
        var c = new MidiEventCollection(1, 480);
        c.AddTrack();
        End(c, 0, 0);
        byte[] bytes = Write(c).ToArray();
        bytes[9] = 2;
        Assert.Throws<InvalidDataException>(() => MidiFileConverter.Import(new MemoryStream(bytes)));
    }

    [Fact]
    public void 読み込み_壊れたファイル_例外()
    {
        Assert.Throws<InvalidDataException>(() => MidiFileConverter.Import(new MemoryStream(new byte[] { 1, 2, 3, 4, 5 })));
        Assert.Throws<InvalidDataException>(() => MidiFileConverter.Import(new MemoryStream(Array.Empty<byte>())));
    }

    [Fact]
    public void トラック名_UTF8とShiftJISを読める()
    {
        Assert.Equal("ピアノ", MidiFileConverter.DecodeText(System.Text.Encoding.UTF8.GetBytes("ピアノ")));
        byte[] sjis = { 0x83, 0x73, 0x83, 0x41, 0x83, 0x6D };
        Assert.Equal("ピアノ", MidiFileConverter.DecodeText(sjis));
        Assert.Equal("Piano", MidiFileConverter.DecodeText(System.Text.Encoding.ASCII.GetBytes("Piano")));
    }

    [Fact]
    public void 引数がnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => MidiFileConverter.Import(null!));
        Assert.Throws<ArgumentNullException>(() => MidiFileConverter.Export(null!, new MemoryStream()));
        Assert.Throws<ArgumentNullException>(() => MidiFileConverter.Export(new SequencerProject(), null!));
    }
}
