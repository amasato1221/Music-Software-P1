using MusicSoftware.Sequencer.Drums;

namespace MusicSoftware.Sequencer.Tests.Drums;

/// <summary>DrumMap のテスト。</summary>
public sealed class DrumMapTests
{
    [Theory]
    [InlineData(36, "キック")] // そのままある音
    [InlineData(35, "キック")] // 別名（判定：別名あり）
    [InlineData(40, "スネア")]
    [InlineData(56, "カウベル")]
    public void Find_音と別名(int note, string name)
    {
        Assert.Equal(name, DrumMap.Find(note)!.Name);
        Assert.Equal(name, DrumMap.NameOf(note));
    }

    [Fact]
    public void Find_ない音はnullで名前はノート番号()
    {
        Assert.Null(DrumMap.Find(60));
        Assert.Equal("ノート 60", DrumMap.NameOf(60));
    }

    [Fact]
    public void 一覧_13音でノート番号とファイル名が重ならない()
    {
        Assert.Equal(13, DrumMap.Sounds.Count);
        Assert.Equal(DrumMap.Sounds.Count, DrumMap.Sounds.Select(s => s.Note).Distinct().Count());
        Assert.Equal(DrumMap.Sounds.Count, DrumMap.Sounds.Select(s => s.FileName).Distinct().Count());
        Assert.Equal(new[] { 42, 44 }, DrumMap.HiHatClosingNotes);
        Assert.Equal(46, DrumMap.OpenHiHatNote);
    }

    [Fact]
    public void 内蔵キット_すべての音のファイルが同梱されている()
    {
        foreach (DrumKitInfo kit in DrumLibrary.Kits)
        {
            foreach (DrumSoundInfo sound in DrumMap.Sounds)
            {
                string path = Path.Combine(DrumTestUtil.BuiltInRoot, kit.Folder, sound.FileName);
                Assert.True(File.Exists(path), path);
                DrumSample sample = DrumSample.Load(path);
                Assert.InRange(sample.Frames, DrumSample.SampleRate / 20, DrumSample.SampleRate * 4);
                Assert.Contains(sample.Data, v => Math.Abs(v) > 0.3f);
            }
        }

        Assert.True(File.Exists(Path.Combine(DrumTestUtil.BuiltInRoot, "CREDITS.md")));
    }
}
