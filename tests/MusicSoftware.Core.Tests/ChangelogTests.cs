using MusicSoftware.Core.Changelog;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

public class ChangelogParserTests
{
    private const string Sample = """
        # 更新履歴

        この前書きは読み飛ばす。

        ## 0.2.0 - 2026-12-10

        ### 追加
        - 更新履歴の画面
          - 入れ子の項目
        * アスタリスクの項目
        -ハイフンだけ（記号として扱わない）

        ## v0.1.0
        - 最初の版

        ## メモ（版数でない見出し）
        - この部分は読み飛ばす

        ## 0.0.1 -
        - 日付の書き方が不正な見出しも読み飛ばす
        """;

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n  ")]
    public void 空_空の一覧(string? markdown)
    {
        Assert.Empty(ChangelogParser.Parse(markdown));
    }

    [Fact]
    public void 見出しがない_空の一覧()
    {
        Assert.Empty(ChangelogParser.Parse("# 更新履歴\n- まだ何もない"));
    }

    [Fact]
    public void 各版を順に読み取る_読めない見出しの部分は飛ばす()
    {
        IReadOnlyList<ChangelogEntry> entries = ChangelogParser.Parse(Sample);
        Assert.Equal(2, entries.Count);

        Assert.Equal("0.2.0", entries[0].Version);
        Assert.Equal("2026-12-10", entries[0].Date);
        Assert.Equal("【追加】\n・更新履歴の画面\n  ・入れ子の項目\n・アスタリスクの項目\n-ハイフンだけ（記号として扱わない）", entries[0].Body);

        Assert.Equal("0.1.0", entries[1].Version);   // 先頭の v は外す
        Assert.Null(entries[1].Date);
        Assert.Equal("・最初の版", entries[1].Body);
    }

    [Fact]
    public void 改行がCRLF_同じように読める()
    {
        IReadOnlyList<ChangelogEntry> entries = ChangelogParser.Parse("## 1.0.0 - 2027-01-01\r\n- A\r\n- B\r\n");
        Assert.Equal("・A\n・B", Assert.Single(entries).Body);
    }

    [Fact]
    public void 本文が空や空行だけ_空文字()
    {
        IReadOnlyList<ChangelogEntry> entries = ChangelogParser.Parse("## 0.3.0\n\n\n## 0.2.0\n## 0.1.0");
        Assert.All(entries, e => Assert.Equal(string.Empty, e.Body));
        Assert.Equal(3, entries.Count);
    }

    [Fact]
    public void シャープ2つの後に空白がない行_本文として扱う()
    {
        Assert.Equal("##メモ", Assert.Single(ChangelogParser.Parse("## 0.1.0\n##メモ")).Body);
    }

    [Theory]
    [InlineData("### 修正", "【修正】")]
    [InlineData("- 項目", "・項目")]
    [InlineData("* 項目", "・項目")]
    [InlineData("    - 深い", "    ・深い")]
    [InlineData("-項目", "-項目")]
    [InlineData("普通の文", "普通の文")]
    [InlineData("", "")]
    public void 一行の表示用の置き換え(string line, string expected)
    {
        Assert.Equal(expected, ChangelogParser.ToDisplay(line));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("### 追加\r\n- A  \r\n\r\n", "【追加】\n・A")]
    public void 一つの版の本文を画面向けにする(string? markdown, string? expected)
    {
        Assert.Equal(expected, ChangelogParser.FormatForDisplay(markdown));
    }

    [Fact]
    public void 版を探す_ないならnull_一覧がnullなら例外()
    {
        IReadOnlyList<ChangelogEntry> entries = ChangelogParser.Parse(Sample);
        Assert.Equal("0.1.0", ChangelogParser.Find(entries, "0.1.0")!.Version);
        Assert.Null(ChangelogParser.Find(entries, "9.9.9"));
        Assert.Throws<ArgumentNullException>(() => ChangelogParser.Find(null!, "0.1.0"));
    }

    [Theory]
    [InlineData("2026-12-10", "バージョン 0.2.0（2026-12-10）")]
    [InlineData(null, "バージョン 0.2.0")]
    public void 見出しの表示(string? date, string expected)
    {
        Assert.Equal(expected, new ChangelogEntry("0.2.0", date, "本文").Title);
    }
}

public class WhatsNewPolicyTests
{
    /// <summary>
    /// 複数条件網羅。入力の全組み合わせ（項目の有無 2 × 前に見た版 3 × 以前の起動 2 × 今の版 4 = 48通り）を、
    /// 仕様をそのまま書いた期待値と比べる。前に見た版は「記録なし / 正しい版数 0.1.0 / 読めない版数」、
    /// 今の版は「新しい / 同じ / 古い / 読めない」。
    /// </summary>
    public static IEnumerable<object?[]> AllCombinations()
    {
        foreach (bool hasEntry in new[] { true, false })
        foreach (string? lastSeen in new[] { null, "0.1.0", "壊れた値" })
        foreach (bool usedBefore in new[] { true, false })
        foreach (string current in new[] { "0.2.0", "0.1.0", "0.0.9", "不正" })
        {
            yield return new object?[] { hasEntry, lastSeen, usedBefore, current };
        }
    }

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void 全組み合わせ(bool hasEntry, string? lastSeen, bool usedBefore, string current)
    {
        bool expected;
        if (!hasEntry)
        {
            expected = false;                       // 項目がなければ出さない
        }
        else if (lastSeen is null)
        {
            expected = usedBefore;                  // 記録なし：以前に使っていたら出す
        }
        else
        {
            expected = lastSeen == "0.1.0" && current == "0.2.0";   // 読める版数どうしで新しいときだけ
        }

        Assert.Equal(expected, WhatsNewPolicy.ShouldShow(lastSeen, usedBefore, current, hasEntry));
    }
}

public class ShellChangelogTests
{
    private const string Changelog = "## 0.1.0 - 2026-12-07\n- 最初の版\n\n## 0.0.9\n- 試作";

    private readonly MemorySettingsStore _settings = new();

    private ShellViewModel Create(string version = "0.1.0", AppSettings? saved = null)
    {
        if (saved is not null)
        {
            _settings.Sections[ModeIds.App] = saved;
        }

        var shell = new ShellViewModel(new[] { new FakeMode("player", 10) }, _settings, new UpdateCoordinator(new FakeUpdateClient()),
            new ImmediateDispatcher(), new RecordingLogger(), version);
        shell.Initialize();
        return shell;
    }

    [Fact]
    public void 更新履歴を読み込む_変更を通知()
    {
        ShellViewModel shell = Create();
        Assert.Empty(shell.Changelog);
        var changed = new List<string?>();
        shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        shell.LoadChangelog(Changelog);
        Assert.Equal(new[] { "0.1.0", "0.0.9" }, shell.Changelog.Select(e => e.Version));
        Assert.Contains(nameof(ShellViewModel.Changelog), changed);
    }

    [Fact]
    public void 更新履歴コマンド_要求イベントが出る_購読者なしでも例外にならない()
    {
        ShellViewModel shell = Create();
        shell.ShowChangelogCommand.Execute(null);   // 購読者なし
        int count = 0;
        shell.ChangelogRequested += (_, _) => count++;
        shell.ShowChangelogCommand.Execute(null);
        Assert.Equal(1, count);
    }

    [Fact]
    public void 初めての起動_出さずに今の版を記録する()
    {
        ShellViewModel shell = Create();
        shell.LoadChangelog(Changelog);
        Assert.Null(shell.TakeWhatsNew());
        Assert.Equal("0.1.0", ((AppSettings)_settings.Sections[ModeIds.App]).LastSeenVersion);
        Assert.Equal(1, _settings.FlushCount);
    }

    [Fact]
    public void 記録の仕組みがない版からの更新_出す_二回目は出さない()
    {
        ShellViewModel shell = Create(saved: new AppSettings { LastModeId = "player" });
        shell.LoadChangelog(Changelog);
        ChangelogEntry? entry = shell.TakeWhatsNew();
        Assert.Equal("0.1.0", entry?.Version);
        Assert.Null(shell.TakeWhatsNew());          // 記録したので次は出ない
        Assert.Equal(1, _settings.FlushCount);      // 同じ版なら書き直さない
    }

    [Fact]
    public void 前の版から更新_出す()
    {
        ShellViewModel shell = Create(saved: new AppSettings { LastModeId = "player", LastSeenVersion = "0.0.9" });
        shell.LoadChangelog(Changelog);
        Assert.Equal("・最初の版", shell.TakeWhatsNew()?.Body);
    }

    [Fact]
    public void 今の版が更新履歴にない_出さないが記録はする()
    {
        ShellViewModel shell = Create(version: "0.5.0", saved: new AppSettings { LastModeId = "player", LastSeenVersion = "0.1.0" });
        shell.LoadChangelog(Changelog);
        Assert.Null(shell.TakeWhatsNew());
        Assert.Equal("0.5.0", shell.AppSettings.LastSeenVersion);
    }
}
