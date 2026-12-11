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
    // 新しい順。0.12.0 は開発中（日付なし）
    private static readonly IReadOnlyList<ChangelogEntry> Entries = new[]
    {
        new ChangelogEntry("0.12.0", null, "・開発中の機能"),
        new ChangelogEntry("0.11.0", "2026-12-10", "・Mac 版"),
        new ChangelogEntry("0.10.0", "2026-12-09", "・GM 音源"),
        new ChangelogEntry("0.9.2", "2026-12-09", "・利用上の注意"),
    };

    private static string[] Versions(IReadOnlyList<ChangelogEntry> entries) => entries.Select(e => e.Version).ToArray();

    /// <summary>
    /// 複数条件網羅。判定に使う入力の全組み合わせ（今の版 4 × 前に見た版 5 × 以前の起動 2 = 40通り）を、
    /// 仕様をそのまま書いた期待値と比べる。今の版は「安定版 0.11.0 / 開発者版 0.12.0-beta.2 / 読めない / 古い 0.9.2」、
    /// 前に見た版は「記録なし / 古い 0.10.0 / 同じ（今の版と同じ文字列）/ 新しい 9.0.0 / 読めない」。
    /// </summary>
    public static IEnumerable<object?[]> AllCombinations()
    {
        foreach (string current in new[] { "0.11.0", "0.12.0-beta.2", "不正", "0.9.2" })
        foreach (string? lastSeen in new[] { null, "0.10.0", "SAME", "9.0.0", "壊れた値" })
        foreach (bool usedBefore in new[] { true, false })
        {
            yield return new object?[] { current, lastSeen, usedBefore };
        }
    }

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void 全組み合わせ(string current, string? lastSeen, bool usedBefore)
    {
        string? seen = lastSeen == "SAME" ? current : lastSeen;
        string[] expected;
        if (current == "不正")
        {
            expected = Array.Empty<string>();                       // 今の版が読めない：出さない
        }
        else if (seen is null)
        {
            // 記録なし：以前に使っていたら今の版（開発者版なら本体の版）の項目だけ
            expected = !usedBefore ? Array.Empty<string>() : current switch
            {
                "0.11.0" => new[] { "0.11.0" },
                "0.12.0-beta.2" => new[] { "0.12.0" },
                _ => new[] { "0.9.2" },
            };
        }
        else if (seen == "0.10.0" && current != "0.9.2")
        {
            // 前に見た版より新しく、今の版の本体以下
            expected = current == "0.11.0" ? new[] { "0.11.0" } : new[] { "0.12.0", "0.11.0" };
        }
        else
        {
            expected = Array.Empty<string>();                       // 同じ・新しい・読めない・今の版の方が古い
        }

        Assert.Equal(expected, Versions(WhatsNewPolicy.SelectEntries(Entries, seen, usedBefore, current)));
    }

    [Fact]
    public void 版を飛ばして更新_間の版もまとめて新しい順に出す()
    {
        IReadOnlyList<ChangelogEntry> result = WhatsNewPolicy.SelectEntries(Entries, "0.9.2", true, "0.11.0");
        Assert.Equal(new[] { "0.11.0", "0.10.0" }, Versions(result));
        Assert.Equal("2026-12-10", result[0].Date);                // 安定版では日付はそのまま
    }

    [Fact]
    public void 開発者版_開発中の版の項目に開発中と付ける()
    {
        IReadOnlyList<ChangelogEntry> result = WhatsNewPolicy.SelectEntries(Entries, "0.11.0", true, "0.12.0-beta.1");
        ChangelogEntry entry = Assert.Single(result);
        Assert.Equal(WhatsNewPolicy.InDevelopmentLabel, entry.Date);
        Assert.Equal("バージョン 0.12.0（開発中）", entry.Title);
        Assert.Equal("・開発中の機能", entry.Body);
    }

    [Theory]
    [InlineData("0.12.0-beta.1", "0.12.0-beta.2", new[] { "0.12.0" })]           // 開発者版の番号が上がった
    [InlineData("0.12.0-beta.2", "0.12.0-beta.2", new string[0])]               // 同じ
    [InlineData("0.12.0-beta.2", "0.12.0-beta.1", new string[0])]               // 下がった
    [InlineData("0.12.0-beta.2", "0.12.0", new[] { "0.12.0" })]                  // 開発者版から同じ版の安定版へ
    [InlineData("0.12.0", "0.12.0-beta.3", new string[0])]                      // 安定版から同じ版の開発者版へ（古い扱い）
    [InlineData("0.10.0", "0.13.0-beta.1", new[] { "0.12.0", "0.11.0" })]        // 開発中の項目がまだない版の開発者版
    public void 開発者版の版の比べ方(string lastSeen, string current, string[] expected)
    {
        Assert.Equal(expected, Versions(WhatsNewPolicy.SelectEntries(Entries, lastSeen, true, current)));
    }

    [Fact]
    public void 開発者版_日付は開発中の版だけ置き換える()
    {
        IReadOnlyList<ChangelogEntry> result = WhatsNewPolicy.SelectEntries(Entries, "0.10.0", true, "0.12.0-beta.1");
        Assert.Equal(new string?[] { WhatsNewPolicy.InDevelopmentLabel, "2026-12-10" }, result.Select(e => e.Date));
    }

    [Fact]
    public void 版数として読めない項目は出さない()
    {
        var entries = new[] { new ChangelogEntry("壊れた", null, "x"), new ChangelogEntry("0.11.0", null, "y") };
        Assert.Equal(new[] { "0.11.0" }, Versions(WhatsNewPolicy.SelectEntries(entries, "0.10.0", true, "0.11.0")));
        Assert.Equal(new[] { "0.11.0" }, Versions(WhatsNewPolicy.SelectEntries(entries, null, true, "0.11.0")));
    }

    [Fact]
    public void 更新履歴が空_出さない_nullは例外()
    {
        Assert.Empty(WhatsNewPolicy.SelectEntries(Array.Empty<ChangelogEntry>(), "0.10.0", true, "0.11.0"));
        Assert.Throws<ArgumentNullException>(() => WhatsNewPolicy.SelectEntries(null!, "0.10.0", true, "0.11.0"));
    }
}

public class AppVersionNumberTests
{
    [Theory]
    [InlineData("0.11.0", "0.11.0", null)]
    [InlineData("0.11.0+abc123", "0.11.0", null)]
    [InlineData("0.12.0-beta.2", "0.12.0", 2)]
    [InlineData("0.12.0-beta.10+sha", "0.12.0", 10)]
    public void 読める(string text, string release, int? preview)
    {
        Assert.True(AppVersionNumber.TryParse(text, out AppVersionNumber v));
        Assert.Equal(Version.Parse(release), v.Release);
        Assert.Equal(preview, v.PreviewNumber);
        Assert.Equal(preview is not null, v.IsPreview);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("abc")]
    [InlineData("0.12")]              // 3桁でない
    [InlineData("0.12.0.1")]          // 4桁
    [InlineData("0.12.0-beta.")]      // 番号なし
    [InlineData("0.12.0-beta.x")]     // 番号が数字でない
    [InlineData("0.12.0-beta.-1")]    // 符号付き
    [InlineData("0.12.0-rc.1")]       // 開発者版以外の印
    [InlineData("x.y.z-beta.1")]      // 本体が読めない
    public void 読めない(string? text)
    {
        Assert.False(AppVersionNumber.TryParse(text, out _));
    }

    [Theory]
    [InlineData("0.11.0", "0.12.0", -1)]               // 本体が違う
    [InlineData("0.12.0", "0.11.0-beta.5", 1)]
    [InlineData("0.12.0", "0.12.0", 0)]                // 両方安定版
    [InlineData("0.12.0", "0.12.0-beta.1", 1)]         // 安定版の方が新しい
    [InlineData("0.12.0-beta.1", "0.12.0", -1)]
    [InlineData("0.12.0-beta.1", "0.12.0-beta.2", -1)] // 両方開発者版
    [InlineData("0.12.0-beta.3", "0.12.0-beta.3", 0)]
    public void 比べる(string a, string b, int expected)
    {
        Assert.True(AppVersionNumber.TryParse(a, out AppVersionNumber x));
        Assert.True(AppVersionNumber.TryParse(b, out AppVersionNumber y));
        Assert.Equal(expected, Math.Sign(x.CompareTo(y)));
    }
}

public class ShellChangelogTests
{
    private const string Changelog = "## 0.2.0\n- 開発中\n\n## 0.1.0 - 2026-12-07\n- 最初の版\n\n## 0.0.9\n- 試作\n\n## 0.0.8\n- 試作の前";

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
        Assert.Equal(new[] { "0.2.0", "0.1.0", "0.0.9", "0.0.8" }, shell.Changelog.Select(e => e.Version));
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
        Assert.Empty(shell.TakeWhatsNew());
        Assert.Equal("0.1.0", ((AppSettings)_settings.Sections[ModeIds.App]).LastSeenVersion);
        Assert.Equal(1, _settings.FlushCount);
    }

    [Fact]
    public void 記録の仕組みがない版からの更新_今の版だけ出す_二回目は出さない()
    {
        ShellViewModel shell = Create(saved: new AppSettings { LastModeId = "player" });
        shell.LoadChangelog(Changelog);
        Assert.Equal(new[] { "0.1.0" }, shell.TakeWhatsNew().Select(e => e.Version));
        Assert.Empty(shell.TakeWhatsNew());         // 記録したので次は出ない
        Assert.Equal(1, _settings.FlushCount);      // 同じ版なら書き直さない
    }

    [Fact]
    public void 前の版から更新_出す()
    {
        ShellViewModel shell = Create(saved: new AppSettings { LastModeId = "player", LastSeenVersion = "0.0.9" });
        shell.LoadChangelog(Changelog);
        Assert.Equal("・最初の版", Assert.Single(shell.TakeWhatsNew()).Body);
    }

    [Fact]
    public void 版を飛ばして更新_間の版も出す()
    {
        ShellViewModel shell = Create(saved: new AppSettings { LastModeId = "player", LastSeenVersion = "0.0.8" });
        shell.LoadChangelog(Changelog);
        Assert.Equal(new[] { "0.1.0", "0.0.9" }, shell.TakeWhatsNew().Select(e => e.Version));
    }

    [Fact]
    public void 開発者版へ更新_開発中の版の項目を出して版を記録する()
    {
        ShellViewModel shell = Create(version: "0.2.0-beta.1", saved: new AppSettings { LastModeId = "player", LastSeenVersion = "0.1.0" });
        shell.LoadChangelog(Changelog);
        ChangelogEntry entry = Assert.Single(shell.TakeWhatsNew());
        Assert.Equal("バージョン 0.2.0（開発中）", entry.Title);
        Assert.Equal("0.2.0-beta.1", shell.AppSettings.LastSeenVersion);
    }

    [Fact]
    public void 今の版が更新履歴にない_出さないが記録はする()
    {
        ShellViewModel shell = Create(version: "0.5.0", saved: new AppSettings { LastModeId = "player", LastSeenVersion = "0.2.0" });
        shell.LoadChangelog(Changelog);
        Assert.Empty(shell.TakeWhatsNew());
        Assert.Equal("0.5.0", shell.AppSettings.LastSeenVersion);
    }
}
