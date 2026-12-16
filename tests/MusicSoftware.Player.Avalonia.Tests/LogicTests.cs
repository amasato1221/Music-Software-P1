using Avalonia;
using Avalonia.Media.Imaging;
using MusicSoftware.Player.Avalonia;
using MusicSoftware.Player.Avalonia.Controls;
using MusicSoftware.Player.Avalonia.Converters;
using MusicSoftware.Player.Chords;
using MusicSoftware.Player.Download;
using MusicSoftware.Player.Models;

namespace MusicSoftware.Player.Avalonia.Tests;

/// <summary>値の変換（再生ボタンの表示・形式名・画像・分・dB）。</summary>
public sealed class ConverterTests
{
    // 判定条件：再生中か（真・偽）
    [Theory]
    [InlineData(true, "⏸", "⏸ 一時停止")]
    [InlineData(false, "▶", "▶ 再生")]
    public void 再生中かでボタンの表示が変わる(bool playing, string icon, string text)
    {
        Assert.Equal(icon, PlayerConverters.PlayPauseIcon.Convert(playing, typeof(string), null, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(text, PlayerConverters.StemPlayPauseText.Convert(playing, typeof(string), null, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(true, "一時停止")]
    [InlineData(false, "再生")]
    public void 再生中かで読み上げ用の名前が変わる(bool playing, string name) =>
        Assert.Equal(name, PlayerConverters.PlayPauseName.Convert(playing, typeof(string), null, System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void 形式は表示名になる()
    {
        foreach (DownloadFormat format in DownloadFormats.All)
        {
            Assert.Equal(format.DisplayName(), PlayerConverters.FormatName.Convert(format, typeof(string), null, System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    // 判定条件：データがない／空／画像でない／画像（4通りで null 以外になるのは画像のときだけ）
    [Fact]
    public void 画像のデータは読めるときだけ画像になる() => Ui.Run(() =>
    {
        Assert.Null(PlayerConverters.DecodeImage(null));
        Assert.Null(PlayerConverters.DecodeImage(Array.Empty<byte>()));
        Assert.Null(PlayerConverters.DecodeImage(new byte[] { 1, 2, 3, 4 }));

        using Bitmap? image = PlayerConverters.DecodeImage(TestImages.Png(600, 300));
        Assert.NotNull(image);
        Assert.Equal(PlayerConverters.CoverDecodeWidth, image.PixelSize.Width);
        Assert.IsType<Bitmap>(PlayerConverters.ImageBytes.Convert(TestImages.Png(10, 10), typeof(Bitmap), null, System.Globalization.CultureInfo.InvariantCulture));
    });

    [Fact]
    public void 分とdBの表示()
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        Assert.Equal("15分", PlayerConverters.MinutesText.Convert(15, typeof(string), null, culture));
        Assert.Equal("+3", PlayerConverters.GainText.Convert(3f, typeof(string), null, culture));
        Assert.Equal("-2", PlayerConverters.GainText.Convert(-2f, typeof(string), null, culture));
        Assert.Equal("0", PlayerConverters.GainText.Convert(0f, typeof(string), null, culture));
    }
}

/// <summary>コードの帯の計算。</summary>
public sealed class ChordLaneMathTests
{
    [Fact]
    public void 区間の四角は割合で決まり幅は最低1()
    {
        var area = new Size(200, 24);
        Assert.Equal(new Rect(50, 0, 100, 24), ChordLaneView.ItemRect(new ChordLaneItem(0.25, 0.75, "C"), area));
        Assert.Equal(new Rect(100, 0, 1, 24), ChordLaneView.ItemRect(new ChordLaneItem(0.5, 0.5, "C"), area));
    }

    // 境界値：文字幅＋4 がちょうど区間の幅なら書く、少しでも超えたら書かない
    [Theory]
    [InlineData(10, 14, true)]
    [InlineData(10, 13.9, false)]
    [InlineData(10, 30, true)]
    public void 文字は収まるときだけ書く(double text, double item, bool expected) =>
        Assert.Equal(expected, ChordLaneView.FitsText(text, item));

    // 0 未満・範囲内・1 超え
    [Theory]
    [InlineData(-0.5, 0)]
    [InlineData(0.25, 50)]
    [InlineData(1.5, 200)]
    public void 再生位置の線は帯の中に収める(double progress, double expected) =>
        Assert.Equal(expected, ChordLaneView.CursorX(progress, 200));
}

/// <summary>ドラッグ＆ドロップの決まり。</summary>
public sealed class PlayerDropTests
{
    private static readonly string Folder = Path.Combine("x", "曲のフォルダ");

    [Fact]
    public void フォルダは中の曲だけを名前順に_ファイルはそのまま足す()
    {
        string file = Path.Combine("x", "single.txt");
        var contents = new[] { Path.Combine(Folder, "b.MP3"), Path.Combine(Folder, "メモ.txt"), Path.Combine(Folder, "A.wav") };

        List<string> result = PlayerDrop.ExpandPaths([Folder, file], p => p == Folder, _ => contents);

        // フォルダの中は対応する形式だけ・大文字小文字を区別しない名前順。ファイルは形式を問わずそのまま（追加時に ViewModel が判定する）
        Assert.Equal(new[] { Path.Combine(Folder, "A.wav"), Path.Combine(Folder, "b.MP3"), file }, result);
    }

    [Fact]
    public void 本物のファイルシステムでもフォルダを下の階層まで探す()
    {
        string root = Path.Combine(Path.GetTempPath(), "player-avalonia-drop-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "sub"));
        try
        {
            File.WriteAllBytes(Path.Combine(root, "sub", "z.flac"), [0]);
            File.WriteAllBytes(Path.Combine(root, "a.mp3"), [0]);
            File.WriteAllBytes(Path.Combine(root, "readme.md"), [0]);

            List<string> result = PlayerDrop.ExpandPaths([root]);

            Assert.Equal(new[] { Path.Combine(root, "a.mp3"), Path.Combine(root, "sub", "z.flac") }, result);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void 引数がないときは例外()
    {
        Assert.Throws<ArgumentNullException>(() => PlayerDrop.ExpandPaths(null!, _ => false, _ => []));
        Assert.Throws<ArgumentNullException>(() => PlayerDrop.ExpandPaths([], null!, _ => []));
        Assert.Throws<ArgumentNullException>(() => PlayerDrop.ExpandPaths([], _ => false, null!));
        Assert.Throws<ArgumentNullException>(() => PlayerDrop.TargetIndex(null!, null));
    }

    // 判定条件：落とした行があるか（ない → 最後、ある → その行）
    [Fact]
    public void 移動先は落とした行_なければ最後()
    {
        var tracks = new List<Track> { new("a.mp3"), new("b.mp3"), new("c.mp3") };
        Assert.Equal(2, PlayerDrop.TargetIndex(tracks, null));
        Assert.Equal(1, PlayerDrop.TargetIndex(tracks, tracks[1]));
    }

    /// <summary>
    /// 複数条件網羅：左ボタン×行の上×絞り込みなし×（横に動いた or 縦に動いた）。
    /// 前の3つのどれかが偽なら動かしても始めない。3つとも真なら、横か縦のどちらかが閾値以上で始める。
    /// </summary>
    [Theory]
    [InlineData(true, true, "", 4, 0, true)]
    [InlineData(true, true, "", 0, 4, true)]
    [InlineData(true, true, "", 4, 4, true)]
    [InlineData(true, true, "", 3.9, -3.9, false)]
    [InlineData(true, true, "", -4, 0, true)]
    [InlineData(true, true, "", 0, -4, true)]
    [InlineData(true, true, "検索", 10, 10, false)]
    [InlineData(true, false, "", 10, 10, false)]
    [InlineData(true, false, "検索", 10, 10, false)]
    [InlineData(false, true, "", 10, 10, false)]
    [InlineData(false, true, "検索", 10, 10, false)]
    [InlineData(false, false, "", 10, 10, false)]
    [InlineData(false, false, "検索", 10, 10, false)]
    public void 並べ替えのドラッグを始める条件(bool left, bool onRow, string search, double dx, double dy, bool expected) =>
        Assert.Equal(expected, PlayerDrop.ShouldStartMove(left, onRow, search, dx, dy, 4));
}

/// <summary>検索で絞り込んだプレイリスト。</summary>
public sealed class FilteredTracksTests
{
    private static PlayerViewModel Create(PlayerFixture f)
    {
        f.Tags.Infos[TestPaths.Song(0)] = new TrackInfo("赤い歌", "歌手A", "", TimeSpan.FromSeconds(60), null);
        f.Tags.Infos[TestPaths.Song(1)] = new TrackInfo("青い歌", "歌手B", "", TimeSpan.FromSeconds(60), null);
        f.Tags.Infos[TestPaths.Song(2)] = new TrackInfo("赤い靴", "歌手C", "", TimeSpan.FromSeconds(60), null);
        return f.CreateWithTracks(3);
    }

    [Fact]
    public void 検索文字で絞り込み_他のプロパティの変化では作り直さない()
    {
        using PlayerViewModel vm = Create(new PlayerFixture());
        using var filtered = new FilteredTracks(vm);
        Assert.Equal(3, filtered.Items.Count);

        vm.SearchText = "赤い";
        Assert.Equal(new[] { "赤い歌", "赤い靴" }, filtered.Items.Select(t => t.Title));
        int count = filtered.RefreshCount;

        vm.Volume = 0.3;   // 検索文字以外の変化
        Assert.Equal(count, filtered.RefreshCount);

        vm.SearchText = "";
        Assert.Equal(3, filtered.Items.Count);
    }

    [Fact]
    public void 曲の追加_並べ替えで作り直し_中身が同じなら作り直さない()
    {
        var f = new PlayerFixture();
        using PlayerViewModel vm = Create(f);
        using var filtered = new FilteredTracks(vm);
        int count = filtered.RefreshCount;

        filtered.Refresh();   // 中身は同じ
        Assert.Equal(count, filtered.RefreshCount);

        vm.MoveTrack(0, 2);
        Assert.Equal(vm.Tracks, filtered.Items);

        vm.AddFiles([TestPaths.Song(3)], playNow: false);
        Assert.Equal(4, filtered.Items.Count);
    }

    // 判定条件：選んでいた曲があるか × 作り直したあとも残っているか
    [Fact]
    public void 選んでいた曲が残るなら選び直す_消えたら選び直さない()
    {
        using PlayerViewModel vm = Create(new PlayerFixture());
        using var filtered = new FilteredTracks(vm);
        Track red = vm.Tracks[0];
        Track blue = vm.Tracks[1];

        // 選んだ曲が残る（一覧の作り直しで選択が外れても戻る）
        vm.SelectedTrack = red;
        filtered.Items.CollectionChanged += (_, e) =>
        {
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset)
            {
                vm.SelectedTrack = null;   // 画面の一覧が選択を外したのと同じ
            }
        };
        vm.SearchText = "赤い";
        Assert.Same(red, vm.SelectedTrack);

        // 選んだ曲が絞り込みで消える
        vm.SearchText = "";
        vm.SelectedTrack = blue;
        vm.SearchText = "赤い";
        Assert.Null(vm.SelectedTrack);

        // 何も選んでいない
        vm.SearchText = "";
        Assert.Null(vm.SelectedTrack);
    }

    [Fact]
    public void 片付けたあとは変化を追わない()
    {
        using PlayerViewModel vm = Create(new PlayerFixture());
        var filtered = new FilteredTracks(vm);
        filtered.Dispose();
        vm.SearchText = "赤い";
        vm.AddFiles([TestPaths.Song(3)], playNow: false);
        Assert.Equal(3, filtered.Items.Count);
        Assert.Throws<ArgumentNullException>(() => new FilteredTracks(null!));
    }
}
