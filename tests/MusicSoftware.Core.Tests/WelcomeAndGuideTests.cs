using System.Reflection;
using System.Text;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>使い方の手引きの読み取り（UserGuideParser）のテスト。</summary>
public class UserGuideParserTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \n ")]
    [InlineData("見出しのない文\n- 箇条書き")]
    [InlineData("## 2段目の見出しだけ")]
    public void 空や見出しがないものは読まない(string? markdown)
    {
        Assert.Null(UserGuideParser.ParsePage(markdown));
    }

    [Fact]
    public void 見出しとモードと本文を読む()
    {
        const string md = "\r\n前書き（読み飛ばす）\r\n# プレイヤー \r\n<!-- mode: player -->\r\n\r\n本文の1行目\r\n## まずやること\r\n### 小見出し\r\n- 「**＋ 曲**」で追加\r\n  * `Space` で再生\r\n1. 番号はそのまま\r\n詳しくは [インストール手順](../インストール手順.md) へ\r\n![画面](images/a.png)\r\n\r\n";
        UserGuidePage page = Assert.IsType<UserGuidePage>(UserGuideParser.ParsePage(md));
        Assert.Equal("プレイヤー", page.Title);
        Assert.Equal("player", page.ModeId);
        Assert.Equal(
            "本文の1行目\n■ まずやること\n【小見出し】\n・「＋ 曲」で追加\n  ・Space で再生\n1. 番号はそのまま\n詳しくは インストール手順 へ",
            page.Body);
    }

    [Theory]
    [InlineData("# 全体\n本文", null, "本文")]                                              // モードの行なし
    [InlineData("# A\n<!--mode:sequencer-->\n本文", "sequencer", "本文")]                   // 空白なしでも読む
    [InlineData("# A\n<!-- mode: player -->\n<!-- mode: synth -->", "player", "<!-- mode: synth -->")]   // 2つ目は本文
    [InlineData("# A\n<!-- mode: プレイヤー -->", null, "<!-- mode: プレイヤー -->")]       // 使えない文字のIDは本文
    [InlineData("# A", null, "")]                                                          // 本文なし
    public void モードの行の読み方(string md, string? modeId, string body)
    {
        UserGuidePage page = UserGuideParser.ParsePage(md)!;
        Assert.Equal(modeId, page.ModeId);
        Assert.Equal(body, page.Body);
    }

    [Fact]
    public void 複数ファイル_渡した順のまま_読めないものは飛ばす()
    {
        IReadOnlyList<UserGuidePage> pages = UserGuideParser.Parse(new[] { "# B", null, "見出しなし", "# A" });
        Assert.Equal(new[] { "B", "A" }, pages.Select(p => p.Title));
        Assert.Throws<ArgumentNullException>(() => UserGuideParser.Parse(null!));
    }

    [Fact]
    public void 最初に見せるページ()
    {
        var pages = new[] { new UserGuidePage("はじめに", null, ""), new UserGuidePage("P", "player", ""), new UserGuidePage("S", "synth", "") };
        Assert.Equal(-1, UserGuideParser.IndexFor(Array.Empty<UserGuidePage>(), "player"));   // ページなし
        Assert.Equal(2, UserGuideParser.IndexFor(pages, "synth"));                              // そのモードのページ
        Assert.Equal(0, UserGuideParser.IndexFor(pages, "browser"));                            // ページのないモード
        Assert.Equal(0, UserGuideParser.IndexFor(pages, null));                                 // モードなし
        Assert.Throws<ArgumentNullException>(() => UserGuideParser.IndexFor(null!, "player"));
    }
}

/// <summary>埋め込んだ手引きの読み込み（UserGuideResources）のテスト。</summary>
public class UserGuideResourcesTests
{
    /// <summary>リソースを差し替えられるアセンブリ。</summary>
    private sealed class FakeAssembly : Assembly
    {
        public Dictionary<string, Func<Stream?>> Resources { get; } = new();

        public override string[] GetManifestResourceNames() => Resources.Keys.ToArray();

        public override Stream? GetManifestResourceStream(string name) => Resources[name]();
    }

    private static Stream Text(string s) => new MemoryStream(Encoding.UTF8.GetBytes(s));

    [Fact]
    public void 頭がUserGuideのものだけを名前の順に読む_読めないものはログに残して飛ばす()
    {
        var assembly = new FakeAssembly();
        assembly.Resources["UserGuide/01_b.md"] = () => Text("# B");
        assembly.Resources["CHANGELOG.md"] = () => Text("# 対象外");
        assembly.Resources["UserGuide/00_a.md"] = () => Text("# A");
        assembly.Resources["UserGuide/02_null.md"] = () => null;
        assembly.Resources["UserGuide/03_io.md"] = () => throw new IOException("読めない");
        assembly.Resources["UserGuide/04_load.md"] = () => throw new FileLoadException("読めない");
        assembly.Resources["UserGuide/05_image.md"] = () => throw new BadImageFormatException("読めない");
        var logger = new RecordingLogger();

        Assert.Equal(new[] { "# A", "# B" }, UserGuideResources.Read(assembly, logger));
        Assert.Equal(
            new[] { "WARN 使い方の手引きを読めませんでした：UserGuide/03_io.md", "WARN 使い方の手引きを読めませんでした：UserGuide/04_load.md", "WARN 使い方の手引きを読めませんでした：UserGuide/05_image.md" },
            logger.Messages);
    }

    [Fact]
    public void ほかの例外は呼び出し元へ_nullは例外()
    {
        var assembly = new FakeAssembly();
        assembly.Resources["UserGuide/a.md"] = () => throw new InvalidOperationException("想定外");
        Assert.Throws<InvalidOperationException>(() => UserGuideResources.Read(assembly, new RecordingLogger()));
        Assert.Throws<ArgumentNullException>(() => UserGuideResources.Read(null!, new RecordingLogger()));
        Assert.Throws<ArgumentNullException>(() => UserGuideResources.Read(assembly, null!));
    }

    [Fact]
    public void 実際のアセンブリ_手引きがなければ空()
    {
        Assert.Empty(UserGuideResources.Read(typeof(UserGuideResourcesTests).Assembly, new RecordingLogger()));
    }
}

/// <summary>ようこそ画面の中身と判定（WelcomeGuide）のテスト。</summary>
public class WelcomeGuideTests
{
    [Fact]
    public void 選択肢はすべての値を1つずつ_ツアー以外は開くモードと次にすることがある()
    {
        Assert.Equal(Enum.GetValues<WelcomeChoice>(), WelcomeGuide.Items.Select(i => i.Choice));
        Assert.All(WelcomeGuide.Items, i =>
        {
            Assert.NotEmpty(i.Title);
            Assert.NotEmpty(i.Description);
            Assert.Equal(i.Choice == WelcomeChoice.Tour, i.Hint is null);
        });
        Assert.Equal(
            new[] { null, ModeIds.Player, ModeIds.Sequencer, ModeIds.Recorder, ModeIds.Player, ModeIds.Sequencer },
            WelcomeGuide.Items.Select(i => i.ModeId));
        Assert.Equal(WelcomeChoice.Tour, WelcomeGuide.Items[0].Choice);   // 機能ツアーをいちばん上に出す
    }

    [Fact]
    public void 探す_ない値はnull()
    {
        Assert.Equal("録音する", WelcomeGuide.Find(WelcomeChoice.Record)?.Title);
        Assert.Null(WelcomeGuide.Find((WelcomeChoice)99));
    }

    /// <summary>複数条件網羅（出したことがあるか × 以前に使ったか の4通り）。</summary>
    [Theory]
    [InlineData(false, false, true)]    // 初めての起動：出す
    [InlineData(false, true, false)]    // 以前から使っている人：出さない
    [InlineData(true, false, false)]    // 出したことがある
    [InlineData(true, true, false)]
    public void 起動時に出すか(bool welcomeShown, bool usedBefore, bool expected)
    {
        Assert.Equal(expected, WelcomeGuide.ShouldShowOnStartup(welcomeShown, usedBefore));
    }
}

/// <summary>シェルのようこそ画面・使い方の手引きのテスト。</summary>
public class ShellWelcomeTests
{
    /// <summary>サンプル曲を開けるテスト用のモード。</summary>
    private sealed class SampleHostMode : IModeModule, ISampleSongHost
    {
        public SampleHostMode(string id, int order) { Id = id; Order = order; }

        public string Id { get; }
        public string DisplayName => Id;
        public string Description => Id;
        public int Order { get; }
        public bool IsAvailable => true;
        public object ViewModel { get; } = new object();
        public bool Result { get; set; } = true;
        public int Opened { get; private set; }

        public bool OpenSampleSong()
        {
            Opened++;
            return Result;
        }

        public void OnActivated() { }
        public void OnDeactivated() { }
        public bool HandleKey(KeyInput key) => false;
        public Task<bool> CanCloseAsync() => Task.FromResult(true);
        public void SaveState() { }
        public void Dispose() { }
    }

    private readonly MemorySettingsStore _settings = new();

    private ShellViewModel Create(AppSettings? saved = null, bool withHost = true, SampleHostMode? host = null)
    {
        if (saved is not null)
        {
            _settings.Sections[ModeIds.App] = saved;
        }

        var modes = new List<IModeModule> { new FakeMode(ModeIds.Player, 10), new FakeMode(ModeIds.Recorder, 40) };
        modes.Add(withHost ? host ?? new SampleHostMode(ModeIds.Sequencer, 30) : new FakeMode(ModeIds.Sequencer, 30));
        var shell = new ShellViewModel(modes, _settings, new UpdateCoordinator(new FakeUpdateClient()),
            new ImmediateDispatcher(), new RecordingLogger(), "1.0.0");
        shell.Initialize();
        return shell;
    }

    /// <summary>複数条件網羅（出したことがあるか × 前回のモードの記録があるか）。</summary>
    [Theory]
    [InlineData(false, null, true)]
    [InlineData(false, "player", false)]
    [InlineData(true, null, false)]
    [InlineData(true, "player", false)]
    public void 起動時に出すか(bool welcomeShown, string? lastModeId, bool expected)
    {
        ShellViewModel shell = Create(new AppSettings { WelcomeShown = welcomeShown, LastModeId = lastModeId });
        Assert.Equal(expected, shell.NeedsWelcome);
    }

    [Fact]
    public void 出したことを記録する_二回目は書き直さない()
    {
        ShellViewModel shell = Create();
        Assert.True(shell.NeedsWelcome);
        shell.MarkWelcomeShown();
        Assert.False(shell.NeedsWelcome);
        Assert.True(((AppSettings)_settings.Sections[ModeIds.App]).WelcomeShown);
        Assert.Equal(1, _settings.FlushCount);
        shell.MarkWelcomeShown();
        Assert.Equal(1, _settings.FlushCount);
    }

    [Theory]
    [InlineData(WelcomeChoice.Listen, ModeIds.Player)]
    [InlineData(WelcomeChoice.Compose, ModeIds.Sequencer)]
    [InlineData(WelcomeChoice.Record, ModeIds.Recorder)]
    [InlineData(WelcomeChoice.SplitParts, ModeIds.Player)]
    public void 選んだモードを開き次にすることを出す(WelcomeChoice choice, string modeId)
    {
        var host = new SampleHostMode(ModeIds.Sequencer, 30);
        ShellViewModel shell = Create(host: host);
        shell.SwitchTo(ModeIds.Recorder == modeId ? ModeIds.Player : ModeIds.Recorder);   // 別のモードから
        Assert.True(shell.ApplyWelcomeChoice(choice));
        Assert.Equal(modeId, shell.CurrentModeId);
        Assert.Equal(WelcomeGuide.Find(choice)!.Hint, shell.StatusMessage);
        Assert.Equal(0, host.Opened);
    }

    [Fact]
    public void サンプル曲_開けたらシーケンサーにして次にすることを出す()
    {
        var host = new SampleHostMode(ModeIds.Sequencer, 30);
        ShellViewModel shell = Create(host: host);
        Assert.True(shell.ApplyWelcomeChoice(WelcomeChoice.OpenSample));
        Assert.Equal(1, host.Opened);
        Assert.Equal(ModeIds.Sequencer, shell.CurrentModeId);
        Assert.Equal(WelcomeGuide.Find(WelcomeChoice.OpenSample)!.Hint, shell.StatusMessage);
    }

    [Fact]
    public void サンプル曲_取り消したらfalse_次にすることは出さない()
    {
        var host = new SampleHostMode(ModeIds.Sequencer, 30) { Result = false };
        ShellViewModel shell = Create(host: host);
        Assert.False(shell.ApplyWelcomeChoice(WelcomeChoice.OpenSample));
        Assert.Equal(1, host.Opened);
        Assert.Equal(string.Empty, shell.StatusMessage);
    }

    [Fact]
    public void サンプル曲_開けるモードがなければ知らせてfalse()
    {
        ShellViewModel shell = Create(withHost: false);
        Assert.False(shell.ApplyWelcomeChoice(WelcomeChoice.OpenSample));
        Assert.Equal(WelcomeGuide.SampleUnavailableMessage, shell.StatusMessage);
        Assert.Equal(ModeIds.Player, shell.CurrentModeId);    // 切り替えない
    }

    [Fact]
    public void 選択肢にない値は例外()
    {
        ShellViewModel shell = Create();
        Assert.Throws<ArgumentOutOfRangeException>(() => shell.ApplyWelcomeChoice((WelcomeChoice)99));
    }

    [Fact]
    public void ヘルプのコマンド_要求イベントが出る_購読者なしでも例外にならない()
    {
        ShellViewModel shell = Create();
        shell.ShowUserGuideCommand.Execute(null);
        shell.ShowWelcomeCommand.Execute(null);
        shell.ShowTourCommand.Execute(null);
        int guide = 0;
        int welcome = 0;
        int tour = 0;
        shell.UserGuideRequested += (_, _) => guide++;
        shell.WelcomeRequested += (_, _) => welcome++;
        shell.TourRequested += (_, _) => tour++;
        shell.ShowUserGuideCommand.Execute(null);
        shell.ShowWelcomeCommand.Execute(null);
        shell.ShowTourCommand.Execute(null);
        Assert.Equal(1, guide);
        Assert.Equal(1, welcome);
        Assert.Equal(1, tour);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ようこそ画面で機能ツアーを選ぶとツアーを求める_モードは変えない(bool subscribed)
    {
        ShellViewModel shell = Create();
        shell.SwitchTo(ModeIds.Recorder);
        int tour = 0;
        if (subscribed)
        {
            shell.TourRequested += (_, _) => tour++;
        }

        Assert.True(shell.ApplyWelcomeChoice(WelcomeChoice.Tour));
        Assert.Equal(subscribed ? 1 : 0, tour);
        Assert.Equal(ModeIds.Recorder, shell.CurrentModeId);
        Assert.Equal(string.Empty, shell.StatusMessage);
    }

    [Fact]
    public void ツアーの場所_モードの指定があれば切り替え_なければそのまま()
    {
        ShellViewModel shell = Create();
        shell.ApplyTourStep(new TourStep(ModeIds.Recorder, null, "見出し", "説明"));
        Assert.Equal(ModeIds.Recorder, shell.CurrentModeId);
        shell.ApplyTourStep(new TourStep(null, TourTargets.Help, "見出し", "説明"));
        Assert.Equal(ModeIds.Recorder, shell.CurrentModeId);
        Assert.Throws<ArgumentNullException>(() => shell.ApplyTourStep(null!));
    }

    [Fact]
    public void 手引きを読み込む_今のモードのページから見せる()
    {
        ShellViewModel shell = Create();
        Assert.Empty(shell.UserGuide);
        Assert.Equal(-1, shell.UserGuideStartIndex);
        var changed = new List<string?>();
        shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        shell.LoadUserGuide(new[] { "# はじめに", "# プレイヤー\n<!-- mode: player -->", "# シーケンサー\n<!-- mode: sequencer -->", null });
        Assert.Equal(3, shell.UserGuide.Count);
        Assert.Contains(nameof(ShellViewModel.UserGuide), changed);
        Assert.Equal(1, shell.UserGuideStartIndex);
        shell.SwitchTo(ModeIds.Sequencer);
        Assert.Equal(2, shell.UserGuideStartIndex);
        shell.SwitchTo(ModeIds.Recorder);
        Assert.Equal(0, shell.UserGuideStartIndex);
    }

    [Fact]
    public void 設定画面のOKでも出したことの記録を引き継ぐ()
    {
        var original = new AppSettings { WelcomeShown = true };
        Assert.True(new SettingsViewModel(original, Array.Empty<DeviceChoice>(), Array.Empty<string>()).ToSettings().WelcomeShown);
    }
}
