using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;
using NAudio.Midi;
using NoteEvent = MusicSoftware.Sequencer.Model.NoteEvent;

namespace MusicSoftware.Sequencer.Tests.TimeChanges;

/// <summary>テンポ・拍子の変化点の保存（.msproj 版 3）と MIDI の読み書きのテスト（Issue #164、U-TC-30〜）。</summary>
public sealed class TimeChangeFileTests
{
    [Fact]
    public void U_TC_30_変化点がなければ版2_あれば版3で保存し_読み戻せる()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        Assert.Equal(SequencerProject.VersionWithoutTimeChanges, p.RequiredVersion);
        Assert.Contains("\"version\": 2", ProjectSerializer.Serialize(p));

        p.TempoChanges.Add(new TempoChange(1920, 90));
        Assert.Equal(SequencerProject.CurrentVersion, p.RequiredVersion);
        Assert.Contains("\"version\": 3", ProjectSerializer.Serialize(p));
        p.TempoChanges.Clear();
        p.MeterChanges.Add(new MeterChange(2, 3, 4));
        string json = ProjectSerializer.Serialize(p);
        Assert.Contains("\"version\": 3", json);

        SequencerProject back = ProjectSerializer.Deserialize(json);
        Assert.Equal(3, back.Version);
        MeterChange m = Assert.Single(back.MeterChanges);
        Assert.Equal((2, 3, 4), (m.BarIndex, m.Numerator, m.Denominator));
    }

    [Fact]
    public void U_TC_31_版4以降は開かない_版2のファイルは変化点なしで開く()
    {
        Assert.Throws<InvalidDataException>(() => ProjectSerializer.Deserialize("""{ "version": 4, "tracks": [] }"""));
        SequencerProject old = ProjectSerializer.Deserialize("""{ "version": 2, "tempo": 100, "tracks": [] }""");
        Assert.Empty(old.TempoChanges);
        Assert.Empty(old.MeterChanges);
        Assert.Equal(2, old.Version);
    }

    [Fact]
    public void U_TC_32_読み込みで変化点を直す_位置0以下と壊れた値は捨て_範囲外は丸め_同じ位置は後_変わらない点は捨てる()
    {
        const string json = """
        {
          "version": 3, "tempo": 120, "numerator": 4, "denominator": 4, "tracks": [],
          "tempoChanges": [
            { "tick": 0, "bpm": 90 },
            { "tick": 960, "bpm": 500 },
            { "tick": 480, "bpm": 120 },
            { "tick": 1920, "bpm": 100 },
            { "tick": 1920, "bpm": 110 },
            null
          ],
          "meterChanges": [
            { "barIndex": 0, "numerator": 3, "denominator": 4 },
            { "barIndex": 1, "numerator": 4, "denominator": 4 },
            { "barIndex": 3, "numerator": 99, "denominator": 3 },
            { "barIndex": 2, "numerator": 3, "denominator": 8 },
            null
          ]
        }
        """;
        SequencerProject p = ProjectSerializer.Deserialize(json);
        Assert.Equal(new[] { (960L, SequencerProject.MaxTempo), (1920L, 110.0) }, p.TempoChanges.Select(t => (t.Tick, t.Bpm)));
        Assert.Equal(new[] { (2, 3, 8), (3, 32, 4) }, p.MeterChanges.Select(m => (m.BarIndex, m.Numerator, m.Denominator)));

        // 一覧が null のファイル
        SequencerProject empty = ProjectSerializer.Deserialize("""{ "version": 3, "tracks": [], "tempoChanges": null, "meterChanges": null }""");
        Assert.Empty(empty.TempoChanges);
        Assert.Empty(empty.MeterChanges);
        Assert.Equal(2, empty.Version);
    }

    [Fact]
    public void U_TC_33_数でないテンポは捨てる()
    {
        var p = new SequencerProject();
        p.TempoChanges.Add(new TempoChange(960, double.NaN));
        p.TempoChanges.Add(new TempoChange(1920, double.PositiveInfinity));
        ProjectSerializer.NormalizeTimeChanges(p);
        Assert.Empty(p.TempoChanges);
    }

    private static MemoryStream Midi(Action<MidiEventCollection> build)
    {
        var c = new MidiEventCollection(1, 480);
        c.AddTrack();
        build(c);
        c.AddEvent(new MetaEvent(MetaEventType.EndTrack, 0, 20000), 0);
        c.PrepareForExport();
        var ms = new MemoryStream();
        MidiFile.Export(ms, c);
        return new MemoryStream(ms.ToArray());
    }

    [Fact]
    public void U_TC_34_MIDIのテンポと拍子の変化をすべて読む()
    {
        using MemoryStream ms = Midi(c =>
        {
            c.AddEvent(new TempoEvent(500000, 0), 0); // 120
            c.AddEvent(new TimeSignatureEvent(0, 4, 2, 24, 8), 0); // 4/4
            c.AddEvent(new TempoEvent(1000000, 1920), 0); // 60
            c.AddEvent(new TimeSignatureEvent(1920, 3, 2, 24, 8), 0); // 2 小節目から 3/4
            c.AddEvent(new TempoEvent(400000, 2000), 0); // 150（小節の途中でもそのまま）
        });
        MidiImportResult r = MidiFileConverter.Import(ms);
        SequencerProject p = r.Project;
        Assert.Empty(r.AdjustedTimeChanges);
        Assert.Equal(120, p.Tempo);
        Assert.Equal(new[] { (1920L, 60.0), (2000L, 150.0) }, p.TempoChanges.Select(t => (t.Tick, t.Bpm)));
        MeterChange m = Assert.Single(p.MeterChanges);
        Assert.Equal((1, 3, 4), (m.BarIndex, m.Numerator, m.Denominator));
    }

    [Fact]
    public void U_TC_35_MIDIで直した変化は件数と位置を残す()
    {
        using MemoryStream ms = Midi(c =>
        {
            c.AddEvent(new TempoEvent(100000, 0), 0); // 600 → 300 に丸める
            c.AddEvent(new TimeSignatureEvent(0, 4, 5, 24, 8), 0); // 4/32 → 4/4
            c.AddEvent(new TimeSignatureEvent(2000, 3, 2, 24, 8), 0); // 小節の途中 → 3 小節目の頭へ
            c.AddEvent(new TempoEvent(6000000, 4000), 0); // 10 → 20 に丸める
        });
        MidiImportResult r = MidiFileConverter.Import(ms);
        SequencerProject p = r.Project;
        Assert.Equal(SequencerProject.MaxTempo, p.Tempo);
        Assert.Equal((4, 4), (p.Numerator, p.Denominator));
        MeterChange m = Assert.Single(p.MeterChanges);
        Assert.Equal((2, 3, 4), (m.BarIndex, m.Numerator, m.Denominator));
        Assert.Equal(new[] { (4000L, SequencerProject.MinTempo) }, p.TempoChanges.Select(t => (t.Tick, t.Bpm)));
        Assert.Equal(4, r.AdjustedTimeChanges.Count);
        Assert.Contains("1小節目のテンポ 600 → 300", r.AdjustedTimeChanges[0] + r.AdjustedTimeChanges[1]);
        Assert.Contains(r.AdjustedTimeChanges, a => a.Contains("4/32 → 4/4", StringComparison.Ordinal));
        Assert.Contains(r.AdjustedTimeChanges, a => a.Contains("3小節目の頭へずらしました", StringComparison.Ordinal));
        Assert.Contains(r.AdjustedTimeChanges, a => a.Contains("10 → 20", StringComparison.Ordinal));
    }

    [Fact]
    public void U_TC_36_MIDIの分子が範囲外なら丸めて残す_テンポ0の値は上限にする()
    {
        using MemoryStream ms = Midi(c =>
        {
            c.AddEvent(new TimeSignatureEvent(0, 40, 2, 24, 8), 0);
            c.AddEvent(new TempoEvent(0, 960), 0);
        });
        MidiImportResult r = MidiFileConverter.Import(ms);
        Assert.Equal(32, r.Project.Numerator);
        Assert.Contains("40/4 → 32/4", Assert.Single(r.AdjustedTimeChanges));
        Assert.Equal(new[] { (960L, SequencerProject.MaxTempo) }, r.Project.TempoChanges.Select(t => (t.Tick, t.Bpm)));
    }

    [Fact]
    public void U_TC_37_MIDIに書き出すと変化点も書き_読み戻せる()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tempo = 100;
        p.TempoChanges.Add(new TempoChange(3840, 140));
        p.MeterChanges.Add(new MeterChange(1, 6, 8));
        p.Tracks[0].Notes.Add(new NoteEvent(0, 480, 60, 100));
        var ms = new MemoryStream();
        MidiFileConverter.Export(p, ms);
        SequencerProject back = MidiFileConverter.Import(new MemoryStream(ms.ToArray())).Project;
        Assert.Equal(100, back.Tempo);
        Assert.Equal(new[] { (3840L, 140.0) }, back.TempoChanges.Select(t => (t.Tick, t.Bpm)));
        MeterChange m = Assert.Single(back.MeterChanges);
        Assert.Equal((1, 6, 8), (m.BarIndex, m.Numerator, m.Denominator));
    }

    [Theory]
    [InlineData(0, 0, false, "")]
    [InlineData(2, 0, true, "2 か所直しました：a0、a1")]
    [InlineData(5, 0, true, "a0、a1、a2 ほか 2 件")]
    [InlineData(0, 3, false, "3 トラックは読み込んでいません")]
    public void U_TC_38_MIDI読み込みのお知らせ(int adjusted, int skipped, bool warning, string contains)
    {
        var result = new MidiImportResult(new SequencerProject(), skipped)
        {
            AdjustedTimeChanges = Enumerable.Range(0, adjusted).Select(i => $"a{i}").ToList(),
        };
        (string message, bool isWarning) = SequencerViewModel.MidiImportMessage(result, "曲.mid");
        Assert.StartsWith("MIDI を読み込みました：曲.mid", message);
        Assert.Equal(warning, isWarning);
        Assert.Contains(contains, message);
    }
}
