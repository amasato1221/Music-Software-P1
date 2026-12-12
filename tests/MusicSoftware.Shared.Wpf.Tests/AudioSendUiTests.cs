using System.Windows;
using System.Windows.Controls;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Shared.Wpf.Controls;

namespace MusicSoftware.Shared.Wpf.Tests;

/// <summary>
/// モード間の音声の受け渡しの画面部品（AudioSendUi、Issue #114）。
/// 条件の組み合わせは docs/tests/モード間受け渡し_テスト仕様書.md の MCC 表を参照。
/// </summary>
public class AudioSendUiTests
{
    private sealed class ImportTarget : IAudioImportTarget
    {
        public List<IReadOnlyList<string>> Calls { get; } = new();

        public void ImportAudioFiles(IReadOnlyList<string> filePaths) => Calls.Add(filePaths);
    }

    private sealed class Status : IStatusReporter
    {
        public List<string> Messages { get; } = new();

        public void Report(string message) => Messages.Add(message);
    }

    private static readonly IReadOnlyList<AudioSendMenuItem> Items = new[]
    {
        new AudioSendMenuItem("プレイヤーで再生", new RelayCommand(() => { })),
        new AudioSendMenuItem("サンプラーのパッドへ", new RelayCommand(() => { }, () => false)),
    };

    // ── ドラッグを始めるか（複数条件網羅：左ボタン × ファイル × 動いた距離） ──

    [Theory]
    [InlineData(true, "a.wav", 4, 0, true)]     // 横に閾値ちょうど
    [InlineData(true, "a.wav", 0, -4, true)]    // 縦（負の向き）
    [InlineData(true, "a.wav", 3, 3, false)]    // どちらも閾値未満
    [InlineData(true, null, 10, 10, false)]     // ファイルなし
    [InlineData(true, "", 10, 10, false)]       // ファイルが空
    [InlineData(false, "a.wav", 10, 10, false)] // 左ボタンを離している
    public void ドラッグを始めるか(bool left, string? path, double dx, double dy, bool expected) =>
        Assert.Equal(expected, AudioSendUi.ShouldStartDrag(left, path, dx, dy, 4, 4));

    [Fact]
    public void メニューの項目は名前と処理をつなぐ_ボタンの下に開く() => Sta.Run(() =>
    {
        IReadOnlyList<MenuItem> items = AudioSendUi.CreateMenuItems(Items);
        Assert.Equal(new object[] { "プレイヤーで再生", "サンプラーのパッドへ" }, items.Select(i => i.Header));
        Assert.Same(Items[1].Command, items[1].Command);

        var button = new Button();
        ContextMenu menu = AudioSendUi.ShowSendMenu(button, Items);
        Assert.Equal(2, menu.Items.Count);
        Assert.Same(button, menu.PlacementTarget);
        Assert.Equal(System.Windows.Controls.Primitives.PlacementMode.Bottom, menu.Placement);
        menu.IsOpen = false;

        Assert.Throws<ArgumentNullException>(() => AudioSendUi.CreateMenuItems(null!));
        Assert.Throws<ArgumentNullException>(() => AudioSendUi.CreateMenu(null!));
        Assert.Throws<ArgumentNullException>(() => AudioSendUi.ShowSendMenu(null!, Items));
    });

    // ── ドラッグのデータ（アプリの中の形を先に見る × エクスプローラーのファイル） ──

    [Fact]
    public void アプリの中のデータはファイルの形も持つ() => Sta.Run(() =>
    {
        DataObject data = AudioSendUi.CreateDragData(new[] { "a.wav" });
        Assert.Equal(new[] { "a.wav" }, (string[]?)data.GetData(DataFormats.FileDrop));
        Assert.Equal(new[] { "a.wav" }, AudioSendUi.GetDroppedPaths(data));
        Assert.Throws<ArgumentNullException>(() => AudioSendUi.CreateDragData(null!));
    });

    [Fact]
    public void エクスプローラーのファイルだけでも取り出す_ファイルでなければ_null() => Sta.Run(() =>
    {
        var files = new DataObject(DataFormats.FileDrop, new[] { "b.mp3" });
        Assert.Equal(new[] { "b.mp3" }, AudioSendUi.GetDroppedPaths(files));
        Assert.Equal(DragDropEffects.Copy, AudioSendUi.EffectsFor(files));

        var text = new DataObject(DataFormats.Text, "文字");
        Assert.Null(AudioSendUi.GetDroppedPaths(text));
        Assert.Equal(DragDropEffects.None, AudioSendUi.EffectsFor(text));

        // 名前はあるが中身の形が違う（配列でない）ものは使わない
        var wrong = new DataObject(AudioFileDrop.DataFormatName, "a.wav");
        Assert.Null(AudioSendUi.GetDroppedPaths(wrong));
        Assert.Throws<ArgumentNullException>(() => AudioSendUi.GetDroppedPaths(null!));
    });

    // ── ドロップの受け付け ──

    [Fact]
    public void 落とした音声を受け取り先へ渡す_音声でなければメッセージ_ファイルでなければ扱わない() => Sta.Run(() =>
    {
        var target = new ImportTarget();
        var status = new Status();
        var area = new Border();
        AudioSendUi.AttachDropTarget(area, target, status);
        Assert.True(area.AllowDrop);

        Assert.True(AudioSendUi.HandleDrop(AudioSendUi.CreateDragData(new[] { "a.wav", "memo.txt" }), target, status));
        Assert.Equal(new[] { "a.wav" }, Assert.Single(target.Calls));

        Assert.True(AudioSendUi.HandleDrop(AudioSendUi.CreateDragData(new[] { "memo.txt" }), target, status));
        Assert.Single(target.Calls);
        Assert.Equal(new[] { AudioFileDrop.NoAudioMessage }, status.Messages);

        Assert.False(AudioSendUi.HandleDrop(new DataObject(DataFormats.Text, "文字"), target, status));
        Assert.Single(status.Messages);

        Assert.Throws<ArgumentNullException>(() => AudioSendUi.AttachDropTarget(null!, target, status));
        Assert.Throws<ArgumentNullException>(() => AudioSendUi.AttachDropTarget(area, null!, status));
        Assert.Throws<ArgumentNullException>(() => AudioSendUi.AttachDropTarget(area, target, null!));
    });

    // ── 一覧からのドラッグ ──

    [Fact]
    public void 押した行から運ぶファイルを決める_行の外と運べない項目は_null() => Sta.Run(() =>
    {
        var list = new ListBox { ItemsSource = new[] { "a.wav", "プリセット" } };
        var window = new Window { Content = list, Width = 300, Height = 200, ShowActivated = false, WindowStyle = WindowStyle.None, Left = -10000 };
        window.Show();
        try
        {
            list.UpdateLayout();
            Func<object, string?> pathOf = item => item as string == "a.wav" ? "C:/a.wav" : null;
            var row0 = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);
            var row1 = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(1);
            Assert.Equal("C:/a.wav", AudioSendUi.PathAt(list, row0, pathOf));
            Assert.Null(AudioSendUi.PathAt(list, row1, pathOf));    // 運べない項目
            Assert.Null(AudioSendUi.PathAt(list, list, pathOf));    // 行の外
            Assert.Null(AudioSendUi.PathAt(list, null, pathOf));    // 押した部品なし

            AudioSendUi.AttachDragSource(list, pathOf);
            Assert.Throws<ArgumentNullException>(() => AudioSendUi.AttachDragSource(null!, pathOf));
            Assert.Throws<ArgumentNullException>(() => AudioSendUi.AttachDragSource(list, null!));
        }
        finally
        {
            window.Close();
        }
    });
}
