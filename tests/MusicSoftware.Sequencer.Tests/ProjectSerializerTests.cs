using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>ProjectSerializer（.msproj）のテスト。</summary>
public class ProjectSerializerTests
{
    [Fact]
    public void 保存して読み込むと同じ内容()
    {
        using var dir = new TempDir();
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tempo = 133.5;
        p.Tracks[0].Name = "メロディ";
        p.Tracks[0].InstrumentPreset = "ピアノ";
        p.Tracks[0].Mute = true;
        p.Tracks[0].Notes.Add(new NoteEvent(10, 20, 30, 40));
        p.Loop = new LoopRange { Enabled = true, StartTick = 100, EndTick = 200 };
        string path = dir.File("a" + ProjectSerializer.Extension);
        ProjectSerializer.Save(p, path);
        Assert.False(File.Exists(path + ".tmp"));
        Assert.Contains("\"tempo\"", File.ReadAllText(path));

        SequencerProject q = ProjectSerializer.Load(path);
        Assert.Equal(133.5, q.Tempo);
        Assert.Equal("メロディ", q.Tracks[0].Name);
        Assert.Equal("ピアノ", q.Tracks[0].InstrumentPreset);
        Assert.True(q.Tracks[0].Mute);
        Assert.Equal((10L, 20L, 30, 40), (q.Tracks[0].Notes[0].StartTick, q.Tracks[0].Notes[0].LengthTicks, q.Tracks[0].Notes[0].Note, q.Tracks[0].Notes[0].Velocity));
        Assert.True(q.Loop.Enabled);
        Assert.Equal(200, q.Loop.EndTick);
    }

    [Theory]
    [InlineData("{ 壊れている")]
    [InlineData("null")]
    [InlineData("{\"version\": 99}")]
    [InlineData("{\"ticksPerQuarter\": 96}")]
    public void 読み込み_読めない内容_例外(string json)
    {
        Assert.Throws<InvalidDataException>(() => ProjectSerializer.Deserialize(json));
    }

    [Fact]
    public void 読み込み_範囲外の値を直す()
    {
        string json = """
        {
          "version": 0, "tempo": 5, "numerator": 99, "denominator": 3, "loop": null,
          "tracks": [
            null,
            { "name": null, "volume": 2, "pan": -1, "notes": [
              null,
              { "startTick": -1, "lengthTicks": 10, "note": 60, "velocity": 100 },
              { "startTick": 0, "lengthTicks": 0, "note": 60, "velocity": 100 },
              { "startTick": 0, "lengthTicks": 10, "note": -1, "velocity": 100 },
              { "startTick": 0, "lengthTicks": 10, "note": 128, "velocity": 100 },
              { "startTick": 0, "lengthTicks": 10, "note": 60, "velocity": 500 },
              { "startTick": 5, "lengthTicks": 10, "note": 127, "velocity": 0 }
            ] }
          ]
        }
        """;
        SequencerProject p = ProjectSerializer.Deserialize(json);
        Assert.Equal(SequencerProject.VersionWithoutTimeChanges, p.Version);
        Assert.Equal(20, p.Tempo);
        Assert.Equal(32, p.Numerator);
        Assert.Equal(4, p.Denominator);
        Assert.NotNull(p.Loop);
        SequencerTrack t = Assert.Single(p.Tracks);
        Assert.Equal("トラック", t.Name);
        Assert.Equal(1f, t.Volume);
        Assert.Equal(0f, t.Pan);
        Assert.Equal(new[] { 127, 1 }, t.Notes.Select(n => n.Velocity));
    }

    [Fact]
    public void 読み込み_トラックがなければ1つ作る_notesがnullなら空_上限を超えた分は読まない()
    {
        SequencerProject empty = ProjectSerializer.Deserialize("{\"tracks\": null}");
        Assert.Single(empty.Tracks);
        SequencerProject noNotes = ProjectSerializer.Deserialize("{\"tracks\": [{\"notes\": null}]}");
        Assert.Empty(noNotes.Tracks[0].Notes);
        string many = "{\"tracks\": [" + string.Join(",", Enumerable.Repeat("{}", SequencerProject.MaxTracks + 4)) + "]}";
        Assert.Equal(SequencerProject.MaxTracks, ProjectSerializer.Deserialize(many).Tracks.Count);
        string exact = "{\"tracks\": [" + string.Join(",", Enumerable.Repeat("{}", SequencerProject.MaxTracks)) + "]}";
        Assert.Equal(SequencerProject.MaxTracks, ProjectSerializer.Deserialize(exact).Tracks.Count);
    }

    [Fact]
    public void 保存_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => ProjectSerializer.Serialize(null!));
    }

    [Fact]
    public void キーと置ける音の制限_保存して読み込む_前の版のファイルは既定値()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.KeyRoot = 5;
        p.ScaleName = Scales.NaturalMinor.Name;
        p.PlacementLimit = PlacementLimit.Scale;
        SequencerProject q = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(p));
        Assert.Equal(5, q.KeyRoot);
        Assert.Equal("マイナー", q.ScaleName);
        Assert.Equal(PlacementLimit.Scale, q.PlacementLimit);

        SequencerProject old = ProjectSerializer.Deserialize("{\"tracks\": [{}]}");
        Assert.Equal(0, old.KeyRoot);
        Assert.Equal("メジャー", old.ScaleName);
        Assert.Equal(PlacementLimit.None, old.PlacementLimit);
    }

    [Fact]
    public void キーと置ける音の制限_範囲外は直す()
    {
        SequencerProject p = ProjectSerializer.Deserialize("{\"keyRoot\": -1, \"scaleName\": \"なし\", \"placementLimit\": 9}");
        Assert.Equal(11, p.KeyRoot);
        Assert.Equal("メジャー", p.ScaleName);
        Assert.Equal(PlacementLimit.None, p.PlacementLimit);
        Assert.Equal("メジャー", ProjectSerializer.Deserialize("{\"scaleName\": null}").ScaleName);
    }
}
