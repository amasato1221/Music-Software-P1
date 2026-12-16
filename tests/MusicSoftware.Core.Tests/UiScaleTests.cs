using System.Text.RegularExpressions;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Theme;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>
/// 表示の大きさ（Issue #125）のテスト。UiScale・UiScaleChoice・SettingsViewModel の表示の大きさ・ThemeFonts。
/// 複合条件の組み合わせは docs/tests/表示の大きさ_テスト仕様書.md の MCC 表を参照。
/// </summary>
public class UiScaleTests
{
    private static readonly DeviceChoice[] NoOutputs = Array.Empty<DeviceChoice>();
    private static readonly string[] NoMidis = Array.Empty<string>();

    // ---- UiScale ----
    [Fact]
    public void 選択肢は90_100_125_150_既定は100()
    {
        Assert.Equal(new[] { 90, 100, 125, 150 }, UiScale.Choices);
        Assert.Equal(100, UiScale.DefaultPercent);
        Assert.Equal(100, new AppSettings().UiScalePercent);
    }

    [Theory]
    [InlineData(90, 90)]      // 選択肢にある（真）
    [InlineData(100, 100)]
    [InlineData(125, 125)]
    [InlineData(150, 150)]
    [InlineData(0, 100)]      // 選択肢にない（偽）
    [InlineData(-50, 100)]
    [InlineData(120, 100)]
    [InlineData(1000, 100)]
    public void Normalize_選択肢にない値は100(int input, int expected) => Assert.Equal(expected, UiScale.Normalize(input));

    [Theory]
    [InlineData(90, 0.9)]
    [InlineData(100, 1.0)]
    [InlineData(125, 1.25)]
    [InlineData(150, 1.5)]
    [InlineData(77, 1.0)]
    public void ToFactor_倍率にする(int percent, double expected) => Assert.Equal(expected, UiScale.ToFactor(percent), 10);

    // ---- UiScaleChoice ----
    [Fact]
    public void 選択肢の表示名_100だけ標準と付く()
    {
        Assert.Equal(new[] { "90%", "100%（標準）", "125%", "150%" }, UiScaleChoice.All.Select(c => c.ToString()));
        Assert.Equal(UiScale.Choices, UiScaleChoice.All.Select(c => c.Percent));
    }

    [Theory]
    [InlineData(125, 125)]
    [InlineData(33, 100)]
    public void Find_選択肢にない値は100(int input, int expected) => Assert.Equal(expected, UiScaleChoice.Find(input).Percent);

    // ---- SettingsViewModel ----
    [Theory]
    [InlineData(150, 150)]
    [InlineData(999, 100)]
    public void 設定画面_保存値を選んだ状態で開く(int saved, int expected)
    {
        var vm = new SettingsViewModel(new AppSettings { UiScalePercent = saved }, NoOutputs, NoMidis);
        Assert.Equal(expected, vm.UiScale.Percent);
        Assert.Same(UiScaleChoice.All, vm.UiScales);
        Assert.False(vm.UiScaleChanged);
    }

    [Fact]
    public void 設定画面_変えるとToSettingsに入り変更ありになる_通知も出る()
    {
        var vm = new SettingsViewModel(new AppSettings { UiScalePercent = 100, BufferMs = 80 }, NoOutputs, NoMidis);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.UiScale = UiScaleChoice.Find(125);

        Assert.Contains(nameof(SettingsViewModel.UiScale), changed);
        Assert.True(vm.UiScaleChanged);
        AppSettings updated = vm.ToSettings();
        Assert.Equal(125, updated.UiScalePercent);
        Assert.Equal(80, updated.BufferMs);
    }

    [Fact]
    public void 設定画面_nullを入れると100に戻る()
    {
        var vm = new SettingsViewModel(new AppSettings { UiScalePercent = 150 }, NoOutputs, NoMidis);
        vm.UiScale = null!;
        Assert.Equal(100, vm.UiScale.Percent);
        Assert.True(vm.UiScaleChanged);
    }

    [Fact]
    public void 設定画面_不正な保存値のまま100を選ぶと変更なし()
    {
        // 保存値 999 は 100% として扱っているので、100% のままなら掛け直さない
        var vm = new SettingsViewModel(new AppSettings { UiScalePercent = 999 }, NoOutputs, NoMidis);
        vm.UiScale = UiScaleChoice.Find(100);
        Assert.False(vm.UiScaleChanged);
        Assert.Equal(100, vm.ToSettings().UiScalePercent);
    }

    [Fact]
    public void 保存して読み直すと表示の大きさが残る()
    {
        string path = Path.Combine(Path.GetTempPath(), "msuiscale_" + Guid.NewGuid(), "settings.json");
        var store = new JsonSettingsStore(path);
        store.Save("app", new AppSettings { UiScalePercent = 150 });
        store.Flush();
        Assert.Equal(150, new JsonSettingsStore(path).Load<AppSettings>("app").UiScalePercent);
    }

    // ---- ThemeFonts ----
    [Theory]
    [InlineData(10.0, true)]                       // 最小値ちょうど（下限 真・有限 真）
    [InlineData(13.0, true)]
    [InlineData(9.5, false)]                       // 下限 偽
    [InlineData(double.PositiveInfinity, false)]   // 下限 真・有限 偽
    [InlineData(double.NaN, false)]                // 下限 偽（NaN の比較は偽）
    public void IsReadable_最小値以上の有限の数だけ真(double size, bool expected) => Assert.Equal(expected, ThemeFonts.IsReadable(size));

    [Fact]
    public void 最小値は10_基本は13() => Assert.Equal((10.0, 13.0), (ThemeFonts.MinimumSize, ThemeFonts.BaseSize));

    /// <summary>
    /// 全画面の XAML・部品のコードに、最小値（10）より小さい文字の指定がないことを確かめる（Issue #125 改善案 2）。
    /// </summary>
    [Fact]
    public void 全画面で最小値より小さい文字を使っていない()
    {
        string src = Path.Combine(FindRepoRoot(), "src");
        var patterns = new[]
        {
            new Regex(@"FontSize=""(?<v>[0-9.]+)""", RegexOptions.Compiled),                       // XAML の属性
            new Regex(@"Property=""FontSize""\s+Value=""(?<v>[0-9.]+)""", RegexOptions.Compiled),  // スタイルの Setter
            new Regex(@"\bFontSize\s*=\s*(?<v>[0-9.]+)\b", RegexOptions.Compiled),                // コードでの指定
        };
        var found = new List<(string File, double Size)>();
        foreach (string file in Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories)
                     .Where(f => f.EndsWith(".xaml", StringComparison.Ordinal) || f.EndsWith(".axaml", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                              && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            string text = File.ReadAllText(file);
            foreach (Regex pattern in patterns)
            {
                foreach (Match m in pattern.Matches(text))
                {
                    found.Add((Path.GetRelativePath(src, file), double.Parse(m.Groups["v"].Value, System.Globalization.CultureInfo.InvariantCulture)));
                }
            }
        }

        // 探し方が壊れて 0 件になっていないこと（ミキサーなどに指定がある）
        Assert.True(found.Count > 20, $"文字の大きさの指定が {found.Count} 件しか見つかりません");
        string[] tooSmall = found.Where(f => !ThemeFonts.IsReadable(f.Size)).Select(f => $"{f.File}: {f.Size}").ToArray();
        Assert.True(tooSmall.Length == 0, "最小値より小さい文字があります:\n" + string.Join("\n", tooSmall));
    }

    private static string FindRepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "MusicSoftware.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("MusicSoftware.slnx が見つかりません。");
    }
}

/// <summary>設定画面で OK を押しても、画面の配置（DockLayout）の保存値を消さない。</summary>
public class SettingsKeepsDockLayoutTests
{
    [Fact]
    public void ToSettings_画面の配置と形式の版を引き継ぐ()
    {
        var current = new AppSettings { DockLayout = "<Layout>配置</Layout>", DockLayoutVersion = 3 };
        AppSettings updated = new SettingsViewModel(current, Array.Empty<DeviceChoice>(), Array.Empty<string>()).ToSettings();
        Assert.Equal("<Layout>配置</Layout>", updated.DockLayout);
        Assert.Equal(3, updated.DockLayoutVersion);
    }
}

/// <summary>設定画面で扱わない項目は、AppSettings に項目が増えてもすべて引き継ぐ（引き継ぎ漏れの再発防止）。</summary>
public class SettingsCopiesAllPropertiesTests
{
    [Fact]
    public void ToSettings_画面で扱わない項目はすべて元の値()
    {
        var current = new AppSettings
        {
            LastModeId = "sequencer",
            Window = new WindowPlacement { Width = 900 },
            DockLayout = "<Layout />",
            DockLayoutVersion = 7,
            LastSeenVersion = "0.13.0",
            WelcomeShown = true,
            KeyBindings = new Dictionary<string, string> { ["a"] = "Ctrl+A" },
            MidiBindings = new Dictionary<string, string> { ["b"] = "CC:0:1" },
            PhoneImportKey = "合言葉",
        };
        AppSettings updated = new SettingsViewModel(current, Array.Empty<DeviceChoice>(), Array.Empty<string>()).ToSettings();

        // 設定画面で編集する項目（ここにないものは引き継がれていなければならない）
        string[] edited =
        {
            nameof(AppSettings.OutputDeviceId), nameof(AppSettings.BufferMs), nameof(AppSettings.MidiInputDevice),
            nameof(AppSettings.AutoUpdate), nameof(AppSettings.UpdateChannel), nameof(AppSettings.SendCrashReports),
            nameof(AppSettings.PhoneImportDestination), nameof(AppSettings.PhoneImportAlwaysOn), nameof(AppSettings.UiScalePercent),
            nameof(AppSettings.OutputLimiter),
        };
        foreach (System.Reflection.PropertyInfo p in typeof(AppSettings).GetProperties().Where(p => p.CanWrite && !edited.Contains(p.Name)))
        {
            Assert.True(Equals(p.GetValue(current), p.GetValue(updated)), $"{p.Name} が引き継がれていません");
        }
    }
}
