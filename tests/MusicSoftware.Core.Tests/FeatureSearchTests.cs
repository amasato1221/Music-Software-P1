using System.Reflection;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>「機能を探す」の一覧・絞り込み・窓の中身の試験（Issue #191）。判定はキー割り当てテスト仕様書 3.14 の表に対応する。</summary>
public class FeatureSearchTests
{
    private static readonly string[] AllModes = { "player", "synth", "sequencer", "recorder", "sampler", "audioedit", "browser" };

    private static ShortcutCatalog Catalog() =>
        ShortcutCatalog.Create(new[] { ("player", "プレイヤー"), ("synth", "シンセ"), ("sequencer", "シーケンサー"), ("recorder", "録音") });

    private static FeatureEntry Entry(string name, string scope = "app", string description = "", params string[] keywords) =>
        new(name, name, scope, description, "X", null, keywords);

    // ───────────── Normalize ─────────────

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("ろくおん", "ロクオン")]          // ひらがな → カタカナ
    [InlineData("ぁゖ", "ァヶ")]                  // 変える範囲の両端
    [InlineData("ゝ゛ァ", "ゝ ゙ァ")]             // 範囲の外（踊り字）は変えない。濁点は NFKC で分かれる
    [InlineData("ＭＰ３ 変換", "mp3変換")]    // 全角 → 半角、大文字 → 小文字、空白を除く
    [InlineData("ｶﾞ", "ガ")]                      // 半角カナ → 全角
    public void 比べる形にそろえる(string? text, string expected)
    {
        Assert.Equal(expected.Replace(" ", string.Empty, StringComparison.Ordinal), FeatureSearch.Normalize(text));
    }

    // ───────────── Build ─────────────

    [Fact]
    public void 一覧_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => FeatureSearch.Build(null!, AllModes));
        Assert.Throws<ArgumentNullException>(() => FeatureSearch.Build(Catalog(), null!));
    }

    [Fact]
    public void 一覧_操作とキーのない機能_機能を探す自身は除く()
    {
        IReadOnlyList<FeatureEntry> entries = FeatureSearch.Build(Catalog(), AllModes);
        FeatureEntry save = Assert.Single(entries, e => e.Id == "File.Save");
        Assert.Equal(("保存", "app", "アプリ全体の操作", "File.Save"), (save.Name, save.Scope, save.Description, save.CommandId));
        Assert.Null(save.Location);
        Assert.Empty(save.Keywords);
        Assert.Contains(entries, e => e.Id == "Sequencer.Quantize" && e.Description == "シーケンサーの操作");
        Assert.DoesNotContain(entries, e => e.Id == FeatureSearch.CommandId);
        Assert.Equal(FeatureSearch.Features.Count, entries.Count(e => e.CommandId is null));
    }

    [Fact]
    public void 一覧_ないモードの操作と機能は除く()
    {
        IReadOnlyList<FeatureEntry> entries = FeatureSearch.Build(Catalog(), new[] { "player" });
        Assert.Contains(entries, e => e.Id == "Player.PlayPause");
        Assert.Contains(entries, e => e.Id == "player.stems");
        Assert.Contains(entries, e => e.Id == "app.feedback");
        Assert.DoesNotContain(entries, e => e.Scope == "sequencer" || e.Scope == "sampler" || e.Scope == "browser");
    }

    [Fact]
    public void キーのない機能_名前は重ならず_場所はツアーの目印_モードは場所と同じ()
    {
        string[] targets = typeof(TourTargets).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (string)f.GetValue(null)!).ToArray();
        Assert.Equal(FeatureSearch.Features.Count, FeatureSearch.Features.Select(f => f.Id).Distinct().Count());
        Assert.All(FeatureSearch.Features, f =>
        {
            Assert.Null(f.CommandId);
            Assert.NotNull(f.Location);
            Assert.Contains(f.Location!.TargetId, targets);
            Assert.Equal(f.Scope == ModeIds.App ? null : f.Scope, f.Location.ModeId);
            Assert.Equal(f.Name, f.Location.Title);
            Assert.EndsWith("にあります。", f.Location.Text, StringComparison.Ordinal);
            Assert.NotEmpty(f.Keywords);
        });
        Assert.Contains(FeatureSearch.Features, f => f.Name == "MP3 に変換");
    }

    // ───────────── Filter ─────────────

    [Fact]
    public void 絞り込み_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => FeatureSearch.Filter(null!, "a", null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void 絞り込み_言葉が空なら全部_表示中のモード_アプリ全体_ほかの順(string? query)
    {
        var entries = new[] { Entry("ほか", "synth"), Entry("全体"), Entry("表示中", "player") };
        Assert.Equal(new[] { "表示中", "全体", "ほか" }, FeatureSearch.Filter(entries, query, "player").Select(e => e.Name));
        Assert.Equal(new[] { "全体", "ほか", "表示中" }, FeatureSearch.Filter(entries, query, null).Select(e => e.Name));
    }

    [Fact]
    public void 絞り込み_名前の先頭_名前の中_それ以外の順()
    {
        var entries = new[]
        {
            Entry("音を録る", keywords: "録音"),     // 別の呼び方だけに入る
            Entry("通常の録音"),                     // 名前の中
            Entry("録音の開始"),                     // 名前の先頭
            Entry("書き出し"),                       // 合わない
        };
        Assert.Equal(new[] { "録音の開始", "通常の録音", "音を録る" }, FeatureSearch.Filter(entries, "録音", null).Select(e => e.Name));
    }

    [Fact]
    public void 絞り込み_言葉はすべて合うものだけ_説明と場所の名前でも探せる()
    {
        var entries = new[]
        {
            Entry("書き出し", "sequencer", "ファイル ▾ → 音声に書き出し", "MP3"),
            Entry("MP3 に変換", "recorder", "録音一覧"),
        };
        Assert.Equal(new[] { "MP3 に変換" }, FeatureSearch.Filter(entries, "mp3 変換", null).Select(e => e.Name));
        Assert.Equal(new[] { "書き出し" }, FeatureSearch.Filter(entries, "音声", null).Select(e => e.Name));
        Assert.Empty(FeatureSearch.Filter(entries, "シーケンサー", null));
        Assert.Equal(new[] { "書き出し" }, FeatureSearch.Filter(entries, "シーケンサー", null, s => s == "sequencer" ? "シーケンサー" : "録音・エフェクト").Select(e => e.Name));
        Assert.Empty(FeatureSearch.Filter(entries, "mp3 ドラム", null));
    }

    [Fact]
    public void 絞り込み_2語目だけ名前に入らなくても_全部が名前に入れば名前の中の扱い()
    {
        var entries = new[] { Entry("前の曲", keywords: "戻る"), Entry("曲を前へ") };
        // 「曲」で始まる・「前」も名前にある →「曲を前へ」が先頭一致。「前の曲」は両方名前にある（名前の中）
        Assert.Equal(new[] { "曲を前へ", "前の曲" }, FeatureSearch.Filter(entries, "曲 前", null).Select(e => e.Name));
        // 「戻る」は別の呼び方だけ → それ以外の扱い
        Assert.Equal(new[] { "前の曲" }, FeatureSearch.Filter(entries, "前 戻る", null).Select(e => e.Name));
    }

    // ───────────── FeatureSearchViewModel ─────────────

    private static FeatureSearchViewModel Vm(IReadOnlyList<FeatureEntry>? entries = null) =>
        new(entries ?? FeatureSearch.Build(Catalog(), AllModes), "sequencer", s => s == "app" ? "アプリ全体" : s, id => id == "Sequencer.Quantize" ? "Q" : string.Empty);

    [Fact]
    public void 窓_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new FeatureSearchViewModel(null!, null, s => s, s => s));
        Assert.Throws<ArgumentNullException>(() => new FeatureSearchViewModel(Array.Empty<FeatureEntry>(), null, null!, s => s));
        Assert.Throws<ArgumentNullException>(() => new FeatureSearchViewModel(Array.Empty<FeatureEntry>(), null, s => s, null!));
    }

    [Fact]
    public void 窓_最初は全部で先頭を選ぶ_行に場所と今のキー()
    {
        FeatureSearchViewModel vm = Vm();
        Assert.True(vm.HasResults);
        Assert.Equal(0, vm.SelectedIndex);
        Assert.Equal("sequencer", vm.SelectedRow!.Entry.Scope);
        Assert.Equal($"{vm.Results.Count} 件", vm.CountText);

        vm.Query = "くおんたいず";
        FeatureSearchRow row = vm.SelectedRow!;
        Assert.Equal(("クオンタイズ", "sequencer：シーケンサーの操作", "Q", true, "実行"), (row.Name, row.Detail, row.KeyText, row.Runs, row.ActionText));
    }

    [Fact]
    public void 窓_場所を示す行はキーなし()
    {
        FeatureSearchViewModel vm = Vm();
        vm.Query = "mp3 変換";
        FeatureSearchRow row = Assert.Single(vm.Results);
        Assert.Equal((string.Empty, false, "場所を示す"), (row.KeyText, row.Runs, row.ActionText));
    }

    [Fact]
    public void 窓_同じ言葉では作り直さず_nullは空にする()
    {
        FeatureSearchViewModel vm = Vm();
        vm.Query = "保存";
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.Query = "保存";
        Assert.Empty(changed);
        vm.Query = null!;
        Assert.Equal(string.Empty, vm.Query);
        Assert.Contains(nameof(FeatureSearchViewModel.Results), changed);
    }

    [Fact]
    public void 窓_見つからなければ選択なし_動かしても何も起きない()
    {
        FeatureSearchViewModel vm = Vm();
        vm.Query = "ありえない言葉";
        Assert.False(vm.HasResults);
        Assert.StartsWith("見つかりません", vm.CountText, StringComparison.Ordinal);
        Assert.Equal(-1, vm.SelectedIndex);
        Assert.Null(vm.SelectedRow);
        vm.MoveSelection(1);
        vm.SelectedIndex = 3;
        Assert.Equal(-1, vm.SelectedIndex);
    }

    [Fact]
    public void 窓_上下で選び_端で止まる_範囲外の番号は端にそろえる()
    {
        FeatureSearchViewModel vm = Vm(new[] { Entry("a1"), Entry("a2"), Entry("a3") });
        vm.MoveSelection(-1);
        Assert.Equal(0, vm.SelectedIndex);
        vm.MoveSelection(+1);
        vm.MoveSelection(+1);
        vm.MoveSelection(+1);
        Assert.Equal(2, vm.SelectedIndex);
        vm.SelectedIndex = -5;
        Assert.Equal(0, vm.SelectedIndex);
        vm.SelectedIndex = 99;
        Assert.Equal("a3", vm.SelectedRow!.Name);

        // 絞り込み直すと先頭を選ぶ（同じ番号 0 でも選んだ行が変わったことを知らせる）
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.SelectedIndex = 0;
        changed.Clear();
        vm.Query = "a";
        Assert.Contains(nameof(FeatureSearchViewModel.SelectedRow), changed);
    }
}
