using System.Reflection;
using MusicSoftware.Core.Changelog;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>新機能ツアー（WhatsNewTour）の選び方と並びのテスト（docs/tests/共通基盤_テスト仕様書.md 3.27）。</summary>
public class WhatsNewTourTests
{
    private static WhatsNewTourItem Item(string id, string version) =>
        new(id, version, new TourStep(null, TourTargets.Menu, $"見出し {id}", $"説明 {id}"));

    // 版の並びがばらばらの定義（同じ版の中は定義の順に出す）
    private static readonly WhatsNewTourItem[] Items =
    {
        Item("b1", "0.13.0"),
        Item("a1", "0.12.0"),
        Item("c1", "0.14.0"),
        Item("b2", "0.13.0"),
        Item("x", "版でない"),
        Item("d1", "0.15.0"),
    };

    private static string[] Ids(IEnumerable<WhatsNewTourItem> items) => items.Select(i => i.Id).ToArray();

    // ---- Select ----

    [Fact]
    public void 選ぶ_定義がnullなら例外() =>
        Assert.Throws<ArgumentNullException>(() => WhatsNewTour.Select(null!, "0.13.0", true, "0.14.0", null));

    [Theory]
    [InlineData("")]
    [InlineData("版でない")]
    public void 選ぶ_今の版が読めなければ出さない(string current) =>
        Assert.Empty(WhatsNewTour.Select(Items, "0.12.0", true, current, null));

    [Fact]
    public void 選ぶ_初めての起動なら出さない() =>
        Assert.Empty(WhatsNewTour.Select(Items, null, usedBefore: false, "0.14.0", null));

    [Theory]
    [InlineData("0.13.0", new[] { "b1", "b2" })]
    [InlineData("0.13.0-beta.2", new[] { "b1", "b2" })]   // 開発者版は本体の版の項目
    [InlineData("0.16.0", new string[0])]                   // 今の版の項目がない
    public void 選ぶ_記録の仕組みがない版からの更新なら今の版の項目だけ(string current, string[] expected) =>
        Assert.Equal(expected, Ids(WhatsNewTour.Select(Items, null, usedBefore: true, current, null)));

    [Theory]
    [InlineData("版でない", "0.14.0")]          // 前に見た版が読めない
    [InlineData("0.14.0", "0.14.0")]            // 同じ版
    [InlineData("0.15.0", "0.14.0")]            // 前に見た版の方が新しい
    [InlineData("0.14.0", "0.14.0-beta.3")]     // 安定版から同じ本体の開発者版（古い）
    [InlineData("0.14.0-beta.2", "0.14.0-beta.2")]
    public void 選ぶ_今の版が前に見た版より新しくなければ出さない(string lastSeen, string current) =>
        Assert.Empty(WhatsNewTour.Select(Items, lastSeen, true, current, null));

    [Theory]
    [InlineData("0.12.0", "0.13.0", new[] { "b1", "b2" })]                  // 1つ上の版
    [InlineData("0.11.0", "0.14.0", new[] { "a1", "b1", "b2", "c1" })]      // 版を飛ばした（古い版から順、0.15.0 は含めない）
    [InlineData("0.13.0", "0.14.0-beta.1", new[] { "c1" })]                 // 開発者版へ：開発中の版の項目を出す
    [InlineData("0.14.0-beta.1", "0.14.0-beta.2", new[] { "c1" })]          // 開発者版を続けて更新
    [InlineData("0.14.0-beta.2", "0.14.0", new[] { "c1" })]                 // 開発者版から同じ本体の安定版
    public void 選ぶ_前に見た版より新しく今の版の本体以下(string lastSeen, string current, string[] expected) =>
        Assert.Equal(expected, Ids(WhatsNewTour.Select(Items, lastSeen, true, current, null)));

    [Fact]
    public void 選ぶ_見たと記録した項目は出さない()
    {
        Assert.Equal(new[] { "a1", "b2", "c1" }, Ids(WhatsNewTour.Select(Items, "0.11.0", true, "0.14.0", new[] { "b1", "関係ない名前" })));
        Assert.Empty(WhatsNewTour.Select(Items, "0.13.0", true, "0.14.0-beta.2", new[] { "c1" }));   // 開発者版で同じ案内を繰り返さない
        Assert.Equal(new[] { "c1" }, Ids(WhatsNewTour.Select(Items, "0.13.0", true, "0.14.0", Array.Empty<string>())));
    }

    // ---- Latest ----

    [Fact]
    public void この版の案内_定義がnullなら例外() =>
        Assert.Throws<ArgumentNullException>(() => WhatsNewTour.Latest(null!, "0.14.0"));

    [Theory]
    [InlineData("版でない", new string[0])]
    [InlineData("0.11.0", new string[0])]                  // 今の版以下に項目がない
    [InlineData("0.12.0", new[] { "a1" })]
    [InlineData("0.13.0", new[] { "b1", "b2" })]           // 同じ版の項目を定義の順に
    [InlineData("0.14.0-beta.1", new[] { "c1" })]          // 開発者版は本体の版の項目
    [InlineData("0.14.5", new[] { "c1" })]                 // 今の版に項目がなければ、それ以下で最も新しい版
    [InlineData("9.0.0", new[] { "d1" })]
    public void この版の案内_今の版の本体以下で最も新しい版の項目(string current, string[] expected) =>
        Assert.Equal(expected, Ids(WhatsNewTour.Latest(Items, current)));

    // ---- KnownAtFirstLaunch ----

    [Fact]
    public void 初回に見たことにする項目_定義がnullなら例外() =>
        Assert.Throws<ArgumentNullException>(() => WhatsNewTour.KnownAtFirstLaunch(null!, "0.14.0"));

    [Theory]
    [InlineData("版でない", new string[0])]
    [InlineData("0.11.0", new string[0])]
    [InlineData("0.13.0-beta.1", new[] { "b1", "a1", "b2" })]   // 定義の順、版の読めない項目は含めない
    [InlineData("0.15.0", new[] { "b1", "a1", "c1", "b2", "d1" })]
    public void 初回に見たことにする項目_今の版の本体以下(string current, string[] expected) =>
        Assert.Equal(expected, WhatsNewTour.KnownAtFirstLaunch(Items, current));

    // ---- BuildSteps ----

    [Fact]
    public void 並びを作る_nullなら例外_項目がなければ空()
    {
        Assert.Throws<ArgumentNullException>(() => WhatsNewTour.BuildSteps(null!));
        Assert.Empty(WhatsNewTour.BuildSteps(Array.Empty<WhatsNewTourItem>()));
    }

    [Fact]
    public void 並びを作る_最初に中央の案内を置き_項目の場所を続ける()
    {
        WhatsNewTourItem[] selected = { Items[0], Items[3] };
        IReadOnlyList<TourStep> steps = WhatsNewTour.BuildSteps(selected);
        Assert.Equal(3, steps.Count);
        Assert.Equal(WhatsNewTour.IntroTitle, steps[0].Title);
        Assert.Null(steps[0].ModeId);
        Assert.Null(steps[0].TargetId);                       // 部品を囲まず吹き出しを中央に出す
        Assert.StartsWith("バージョン 0.13.0 で追加・変更された 2 か所", steps[0].Text);
        Assert.Contains("ヘルプ → この版の新機能ツアー", steps[0].Text);
        Assert.Same(selected[0].Step, steps[1]);
        Assert.Same(selected[1].Step, steps[2]);
    }

    [Fact]
    public void 並びを作る_版をまたぐときは最初と最後の版を出す()
    {
        IReadOnlyList<TourStep> steps = WhatsNewTour.BuildSteps(new[] { Items[1], Items[0], Items[2] });
        Assert.StartsWith("バージョン 0.12.0～0.14.0 で追加・変更された 3 か所", steps[0].Text);
    }

    // ---- 定義の中身 ----

    [Fact]
    public void 定義_名前は重ならず_版は読めて_名前は版で始まる()
    {
        Assert.NotEmpty(WhatsNewTour.Items);
        Assert.Equal(WhatsNewTour.Items.Count, WhatsNewTour.Items.Select(i => i.Id).Distinct().Count());
        Assert.All(WhatsNewTour.Items, i =>
        {
            Assert.True(AppVersionNumber.TryParse(i.Version, out AppVersionNumber v), i.Id);
            Assert.False(v.IsPreview, $"{i.Id}: 版は本体の版数（-beta を付けない）");
            Assert.StartsWith(i.Version + ".", i.Id);
            Assert.False(string.IsNullOrWhiteSpace(i.Step.Title));
            Assert.False(string.IsNullOrWhiteSpace(i.Step.Text));
        });
    }

    [Fact]
    public void 定義_古い版から順に並ぶ()
    {
        AppVersionNumber[] versions = WhatsNewTour.Items.Select(i => { AppVersionNumber.TryParse(i.Version, out AppVersionNumber v); return v; }).ToArray();
        Assert.Equal(versions.OrderBy(v => v), versions);
    }

    [Fact]
    public void 定義_目印はTourTargetsの定数_モードは既知のモード()
    {
        string[] constants = typeof(TourTargets).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral)
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToArray();
        string?[] knownModes = FeatureTour.Steps.Select(s => s.ModeId).Distinct().ToArray();
        Assert.All(WhatsNewTour.Items, i =>
        {
            Assert.Contains(i.Step.TargetId, constants);
            Assert.Contains(i.Step.ModeId, knownModes);
        });
    }

    [Fact]
    public void 定義_0_14_0は7か所()
    {
        Assert.Equal(
            new[] { TourTargets.StatusBar, TourTargets.FileMenu, TourTargets.ToolsMenu, TourTargets.PlayerStems, TourTargets.SequencerAssist, TourTargets.SequencerTracks, TourTargets.Help },
            WhatsNewTour.Items.Where(i => i.Version == "0.14.0").Select(i => i.Step.TargetId));
    }

    [Fact]
    public void 定義_0_15_0に内蔵ループとシンセの音色を案内する()
    {
        // Issue #176 の分だけを確かめる（ほかの Issue の PR も 0.15.0 に項目を足す）
        WhatsNewTourItem loops = Assert.Single(WhatsNewTour.Items, i => i.Id == "0.15.0.builtInLoops");
        Assert.Equal(("0.15.0", "browser", TourTargets.BrowserSearch), (loops.Version, loops.Step.ModeId, loops.Step.TargetId));
        WhatsNewTourItem presets = Assert.Single(WhatsNewTour.Items, i => i.Id == "0.15.0.synthPresets");
        Assert.Equal(("0.15.0", ModeIds.Synth, TourTargets.SynthPreset), (presets.Version, presets.Step.ModeId, presets.Step.TargetId));
    }

    [Fact]
    public void 定義_0_15_0に一覧が空のときの案内を録音一覧で案内する()
    {
        // Issue #190 の分だけを確かめる
        WhatsNewTourItem item = Assert.Single(WhatsNewTour.Items, i => i.Id == "0.15.0.emptyListHints");
        Assert.Equal(("0.15.0", ModeIds.Recorder, TourTargets.RecorderRecordings), (item.Version, item.Step.ModeId, item.Step.TargetId));
        Assert.Contains("絞り込みを外す", item.Step.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void 定義_0_15_0にライセンス一覧をヘルプで案内する()
    {
        // ほかの Issue の PR も 0.15.0 に項目を足すので、ライセンス一覧（Issue #177）の分だけを確かめる
        WhatsNewTourItem item = Assert.Single(WhatsNewTour.Items, i => i.Id == "0.15.0.licenses");
        Assert.Equal("0.15.0", item.Version);
        Assert.Equal(TourTargets.Help, item.Step.TargetId);
        Assert.Null(item.Step.ModeId);
        Assert.Contains("ライセンス一覧", item.Step.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void 定義_0_15_0にキーの一覧をヘルプで案内する()
    {
        // Issue #182 の分だけを確かめる
        WhatsNewTourItem item = Assert.Single(WhatsNewTour.Items, i => i.Id == "0.15.0.keyHints");
        Assert.Equal(("0.15.0", null, TourTargets.Help), (item.Version, item.Step.ModeId, item.Step.TargetId));
        Assert.Contains("キーの一覧", item.Step.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void 定義_0_15_0に機能を探すをヘルプで案内する()
    {
        // Issue #191 の分だけを確かめる
        WhatsNewTourItem item = Assert.Single(WhatsNewTour.Items, i => i.Id == "0.15.0.findFeature");
        Assert.Equal(("0.15.0", null, TourTargets.Help), (item.Version, item.Step.ModeId, item.Step.TargetId));
        Assert.Contains("機能を探す", item.Step.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void 定義_0_15_0に録音のメーターがある()
    {
        WhatsNewTourItem item = Assert.Single(WhatsNewTour.Items, i => i.Id == "0.15.0.recorderMeter");
        Assert.Equal("0.15.0", item.Version);
        Assert.Equal(ModeIds.Recorder, item.Step.ModeId);
        Assert.Equal(TourTargets.RecorderMeter, item.Step.TargetId);
    }

    [Fact]
    public void 定義_0_15_0にシーケンサーのアレンジ画面がある()
    {
        WhatsNewTourItem item = Assert.Single(WhatsNewTour.Items, i => i.Id == "0.15.0.sequencerArrange");
        Assert.Equal("0.15.0", item.Version);
        Assert.Equal(ModeIds.Sequencer, item.Step.ModeId);
        Assert.Equal(TourTargets.SequencerArrange, item.Step.TargetId);
    }

    [Fact]
    public void 定義_0_15_0にミキサーと負荷がある()
    {
        WhatsNewTourItem mixer = Assert.Single(WhatsNewTour.Items, i => i.Id == "0.15.0.mixerMeters");
        Assert.Equal((ModeIds.Sequencer, TourTargets.SequencerMixer), (mixer.Step.ModeId, mixer.Step.TargetId));
        WhatsNewTourItem load = Assert.Single(WhatsNewTour.Items, i => i.Id == "0.15.0.audioLoad");
        Assert.Equal(((string?)null, TourTargets.StatusBar), (load.Step.ModeId, load.Step.TargetId));
    }

    [Fact]
    public void 定義_0_15_0にトラックの右クリックメニューがある()
    {
        WhatsNewTourItem item = Assert.Single(WhatsNewTour.Items, i => i.Id == "0.15.0.trackMenu");
        Assert.Equal("0.15.0", item.Version);
        Assert.Equal(ModeIds.Sequencer, item.Step.ModeId);
        Assert.Equal(TourTargets.SequencerTracks, item.Step.TargetId);
        Assert.Contains("複製", item.Step.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void 定義_0_15_0に小節の操作とマーカーがある()
    {
        WhatsNewTourItem item = Assert.Single(WhatsNewTour.Items, i => i.Id == "0.15.0.barsMarkers");
        Assert.Equal("0.15.0", item.Version);
        Assert.Equal((ModeIds.Sequencer, TourTargets.SequencerMarkers), (item.Step.ModeId, item.Step.TargetId));
        Assert.Contains("マーカー", item.Step.Text, StringComparison.Ordinal);
        Assert.Contains("小節", item.Step.Text, StringComparison.Ordinal);
    }
}

/// <summary>シェルでの新機能ツアー（見た記録・ヘルプのメニュー）のテスト。</summary>
public class ShellWhatsNewTourTests
{
    private static readonly WhatsNewTourItem[] Items =
    {
        new("0.1.0.a", "0.1.0", new TourStep(null, TourTargets.Menu, "A", "a")),
        new("0.2.0.b", "0.2.0", new TourStep(ModeIds.Player, TourTargets.PlayerAdd, "B", "b")),
        new("0.2.0.c", "0.2.0", new TourStep(null, TourTargets.Help, "C", "c")),
    };

    private readonly MemorySettingsStore _settings = new();

    private ShellViewModel Create(string version, AppSettings? saved = null)
    {
        if (saved is not null)
        {
            _settings.Sections[ModeIds.App] = saved;
        }

        var shell = new ShellViewModel(new[] { new FakeMode("player", 10) }, _settings, new UpdateCoordinator(new FakeUpdateClient()),
            new ImmediateDispatcher(), new RecordingLogger(), version)
        {
            WhatsNewTourItems = Items,
        };
        shell.Initialize();
        return shell;
    }

    [Fact]
    public void 既定の定義はWhatsNewTourのItems()
    {
        var shell = new ShellViewModel(new[] { new FakeMode("player", 10) }, _settings, new UpdateCoordinator(new FakeUpdateClient()),
            new ImmediateDispatcher(), new RecordingLogger(), "0.1.0");
        Assert.Same(WhatsNewTour.Items, shell.WhatsNewTourItems);
    }

    [Fact]
    public void 更新して最初の起動_案内を返し見たと記録する_二回目は出さない()
    {
        ShellViewModel shell = Create("0.2.0", new AppSettings { LastModeId = "player", LastSeenVersion = "0.1.0" });
        shell.TakeWhatsNew();
        int flushes = _settings.FlushCount;
        IReadOnlyList<TourStep> steps = shell.TakeWhatsNewTour();
        Assert.Equal(new[] { WhatsNewTour.IntroTitle, "B", "C" }, steps.Select(s => s.Title));
        Assert.Equal(new[] { "0.2.0.b", "0.2.0.c" }, shell.AppSettings.SeenWhatsNewTourIds);
        Assert.Equal(flushes + 1, _settings.FlushCount);
        Assert.Empty(shell.TakeWhatsNewTour());             // 受け取ったので次は空（保存もしない）
        Assert.Equal(flushes + 1, _settings.FlushCount);
    }

    [Fact]
    public void 変更点を選ぶ前は案内しない() =>
        Assert.Empty(Create("0.2.0", new AppSettings { LastModeId = "player", LastSeenVersion = "0.1.0" }).TakeWhatsNewTour());

    [Fact]
    public void 開発者版を続けて更新_見た案内は出さず新しく足した案内だけ()
    {
        ShellViewModel shell = Create("0.2.0-beta.2", new AppSettings { LastModeId = "player", LastSeenVersion = "0.2.0-beta.1", SeenWhatsNewTourIds = new List<string> { "0.2.0.b" } });
        shell.TakeWhatsNew();
        Assert.Equal(new[] { WhatsNewTour.IntroTitle, "C" }, shell.TakeWhatsNewTour().Select(s => s.Title));
        Assert.Equal(new[] { "0.2.0.b", "0.2.0.c" }, shell.AppSettings.SeenWhatsNewTourIds);   // 重ねて記録しない
    }

    [Fact]
    public void 初めての起動_案内せず今の版までの案内を見たことにする()
    {
        ShellViewModel shell = Create("0.2.0-beta.1");
        shell.TakeWhatsNew();
        Assert.Empty(shell.TakeWhatsNewTour());
        Assert.Equal(new[] { "0.1.0.a", "0.2.0.b", "0.2.0.c" }, shell.AppSettings.SeenWhatsNewTourIds);
        Assert.Equal(new[] { "0.1.0.a", "0.2.0.b", "0.2.0.c" }, ((AppSettings)_settings.Sections[ModeIds.App]).SeenWhatsNewTourIds);
    }

    [Fact]
    public void 記録の仕組みがない版からの更新_今の版の案内を出す_見たことにはしない()
    {
        ShellViewModel shell = Create("0.2.0", new AppSettings { LastModeId = "player" });
        shell.TakeWhatsNew();
        Assert.Equal(3, shell.TakeWhatsNewTour().Count);
    }

    [Fact]
    public void 同じ版での起動_案内しない_記録も変えない()
    {
        ShellViewModel shell = Create("0.2.0", new AppSettings { LastModeId = "player", LastSeenVersion = "0.2.0" });
        shell.TakeWhatsNew();
        Assert.Empty(shell.TakeWhatsNewTour());
        Assert.Null(shell.AppSettings.SeenWhatsNewTourIds);
        Assert.Equal(0, _settings.FlushCount);
    }

    [Fact]
    public void ヘルプの新機能ツアー_この版の案内で要求を出す_案内がない版では押せない()
    {
        ShellViewModel shell = Create("0.2.0");
        Assert.Equal(new[] { WhatsNewTour.IntroTitle, "B", "C" }, shell.LatestWhatsNewTourSteps.Select(s => s.Title));
        Assert.True(shell.ShowWhatsNewTourCommand.CanExecute(null));
        shell.ShowWhatsNewTourCommand.Execute(null);        // 購読者なしでも例外にならない
        int count = 0;
        shell.WhatsNewTourRequested += (_, _) => count++;
        shell.ShowWhatsNewTourCommand.Execute(null);
        Assert.Equal(1, count);

        ShellViewModel old = Create("0.0.9");
        Assert.Empty(old.LatestWhatsNewTourSteps);
        Assert.False(old.ShowWhatsNewTourCommand.CanExecute(null));
    }

    [Fact]
    public void 設定画面で保存しても見た記録を引き継ぐ()
    {
        var original = new AppSettings { SeenWhatsNewTourIds = new List<string> { "0.2.0.b" } };
        var vm = new SettingsViewModel(original, new[] { new DeviceChoice(null, "既定のデバイス") }, Array.Empty<string>());
        Assert.Same(original.SeenWhatsNewTourIds, vm.ToSettings().SeenWhatsNewTourIds);
    }
}
