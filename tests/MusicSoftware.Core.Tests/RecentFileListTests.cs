using MusicSoftware.Core.Files;

namespace MusicSoftware.Core.Tests;

/// <summary>最近使ったファイルの一覧（RecentFileList）のテスト（U-RF-xx）。条件の組み合わせは docs/tests/ファイルメニュー_テスト仕様書.md の MCC 表。</summary>
public class RecentFileListTests
{
    private static string P(string name) => Path.Combine(Path.GetTempPath(), name);

    [Fact]
    public void U_RF_01_保存値がnullなら空()
    {
        Assert.Empty(RecentFileList.Load(null).Items);
        Assert.Empty(RecentFileList.Load(Array.Empty<RecentFileEntry>()).Items);
    }

    [Fact]
    public void U_RF_02_読み込み_null_空のパス_空のモード_重複を飛ばす()
    {
        var saved = new RecentFileEntry?[]
        {
            new() { Path = P("a.msproj"), ModeId = "sequencer" },  // 全部 F → 入る
            null,                                                  // 1つ目が T
            new() { Path = " ", ModeId = "sequencer" },            // 2つ目が T
            new() { Path = null, ModeId = "sequencer" },
            new() { Path = P("b.wav"), ModeId = "" },              // 3つ目が T
            new() { Path = P("c.wav"), ModeId = null },
            new() { Path = P("A.MSPROJ"), ModeId = "player" },     // 4つ目が T（大文字・小文字の違いは同じファイル）
            new() { Path = P("d.m3u8"), ModeId = "player" },
        };
        RecentFileList list = RecentFileList.Load(saved);
        Assert.Equal(new[] { P("a.msproj"), P("d.m3u8") }, list.Items.Select(f => f.Path));
        Assert.Equal(new[] { "sequencer", "player" }, list.Items.Select(f => f.ModeId));
    }

    [Fact]
    public void U_RF_03_読み込み_上限を超えた分は捨てる()
    {
        IEnumerable<RecentFileEntry> saved = Enumerable.Range(0, 15).Select(i => new RecentFileEntry { Path = P($"{i}.wav"), ModeId = "audioedit" });
        RecentFileList list = RecentFileList.Load(saved);
        Assert.Equal(RecentFileList.MaxCount, list.Items.Count);
        Assert.Equal(P("0.wav"), list.Items[0].Path);
        Assert.Equal(P("9.wav"), list.Items[^1].Path);
    }

    [Theory]
    [InlineData(null, "player")]     // パスが空（T, -）
    [InlineData("", "player")]
    [InlineData("x.wav", null)]      // モードが空（F, T）
    [InlineData("x.wav", " ")]
    public void U_RF_04_追加_空のパスかモードは無視(string? path, string? mode)
    {
        var list = new RecentFileList();
        Assert.False(list.Add(path, mode));
        Assert.Empty(list.Items);
    }

    [Fact]
    public void U_RF_05_追加_新しい順_同じファイルは先頭へ移してモードを新しくする()
    {
        var list = new RecentFileList();
        Assert.True(list.Add(P("a.wav"), "player"));         // F, F → 入る（重複なし）
        Assert.True(list.Add(P("b.wav"), "player"));
        Assert.True(list.Add(P("A.WAV"), "audioedit"));      // 重複あり → 先頭へ移す
        Assert.Equal(new[] { P("A.WAV"), P("b.wav") }, list.Items.Select(f => f.Path));
        Assert.Equal("audioedit", list.Items[0].ModeId);
    }

    [Fact]
    public void U_RF_06_追加_上限を超えたら一番古いものを捨てる()
    {
        var list = new RecentFileList();
        for (int i = 0; i < RecentFileList.MaxCount; i++)
        {
            list.Add(P($"{i}.wav"), "player");
        }

        Assert.Equal(RecentFileList.MaxCount, list.Items.Count);   // ちょうど上限（超えない）
        Assert.Equal(P("0.wav"), list.Items[^1].Path);
        list.Add(P("new.wav"), "player");                          // 上限を超える
        Assert.Equal(RecentFileList.MaxCount, list.Items.Count);
        Assert.Equal(P("new.wav"), list.Items[0].Path);
        Assert.DoesNotContain(list.Items, f => f.Path == P("0.wav"));
    }

    [Fact]
    public void U_RF_07_外す_消去_書き出し()
    {
        var list = new RecentFileList();
        list.Add(P("a.wav"), "player");
        list.Add(P("b.msproj"), "sequencer");
        Assert.False(list.Remove(P("none.wav")));
        Assert.True(list.Remove(P("A.wav")));
        Assert.Equal(new[] { P("b.msproj") }, list.Items.Select(f => f.Path));

        List<RecentFileEntry> exported = list.Export();
        Assert.Single(exported);
        Assert.Equal(P("b.msproj"), exported[0].Path);
        Assert.Equal("sequencer", exported[0].ModeId);
        Assert.Equal(P("b.msproj"), RecentFileList.Load(exported).Items[0].Path);   // 書き出したものを読み戻せる

        list.Clear();
        Assert.Empty(list.Items);
    }

    [Fact]
    public void U_RF_08_メニューの見出し_9件目までアクセスキー_下線は二重にする()
    {
        var file = new RecentFile(P("my_song.msproj"), "sequencer");
        Assert.Equal("my_song.msproj", file.FileName);
        Assert.Equal("_1 my__song.msproj（シーケンサー）", RecentFileList.MenuHeader(0, file, "シーケンサー"));
        Assert.Equal("_9 my__song.msproj（シーケンサー）", RecentFileList.MenuHeader(8, file, "シーケンサー"));
        Assert.Equal("10 my__song.msproj（シーケンサー）", RecentFileList.MenuHeader(9, file, "シーケンサー"));
        Assert.Throws<ArgumentNullException>(() => RecentFileList.MenuHeader(0, null!, "x"));
    }
}
