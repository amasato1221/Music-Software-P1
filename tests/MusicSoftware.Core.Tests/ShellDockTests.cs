using MusicSoftware.Core.Layout;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>シェルのパネル（素材ブラウザなど）と配置の保存（U-SH-DK-01〜。詳細設計書 2.13）。</summary>
public class ShellDockTests
{
    private readonly FakeMode _player = new("player", 10);
    private readonly FakeUndoableMode _seq = new("sequencer", 30);
    private readonly FakePanelMode _browser = new("browser", 70);
    private readonly MemorySettingsStore _settings = new();

    private ShellViewModel Create(bool initialize = true, params IModeModule[] modes)
    {
        var shell = new ShellViewModel(
            modes.Length > 0 ? modes : new IModeModule[] { _player, _seq, _browser }, _settings,
            new UpdateCoordinator(new FakeUpdateClient()), new ImmediateDispatcher(), new RecordingLogger(), "1.0.0");
        if (initialize)
        {
            shell.Initialize();
        }

        return shell;
    }

    private static KeyInput Key(string key, bool ctrl = false, bool shift = false) => new(key, true, false, ctrl, shift, false);

    [Fact]
    public void U_SH_DK_01_パネルだけでモード画面がなければ作れない()
    {
        var ex = Assert.Throws<ArgumentException>(() => Create(false, _browser));
        Assert.Equal("modes", ex.ParamName);
    }

    [Fact]
    public void U_SH_DK_02_配置の計画とパネルの判定()
    {
        ShellViewModel shell = Create();
        Assert.Equal(new[] { "player", "sequencer" }, shell.DockPlan.DocumentIds);
        Assert.True(shell.IsPanel("browser"));
        Assert.False(shell.IsPanel("player"));
        Assert.False(shell.IsPanel(null));
    }

    [Theory]
    [InlineData("sequencer", "sequencer")]   // 前回のモード画面
    [InlineData("browser", "player")]        // 前回がパネルなら先頭のモード画面
    [InlineData("none", "player")]           // 知らない ID
    [InlineData(null, "player")]             // 記録なし
    public void U_SH_DK_03_初期化ではパネルを選ばない(string? last, string expected)
    {
        _settings.Sections[ModeIds.App] = new AppSettings { LastModeId = last };
        ShellViewModel shell = Create();
        Assert.Equal(expected, shell.CurrentModeId);
        Assert.DoesNotContain("Activated", _browser.Calls);
    }

    [Fact]
    public void U_SH_DK_04_先頭がパネルでも初期化は先頭のモード画面を選ぶ()
    {
        var panelFirst = new FakePanelMode("lib", 1);
        ShellViewModel shell = Create(true, panelFirst, _player);
        Assert.Equal("player", shell.CurrentModeId);
        Assert.Equal(1, shell.SelectedIndex);
    }

    [Fact]
    public void U_SH_DK_05_パネルを選ぶと選択は変えず表示を求める()
    {
        ShellViewModel shell = Create();
        var requested = new List<string>();
        shell.PanelRequested += (_, id) => requested.Add(id);
        _player.Calls.Clear();

        shell.SelectedIndex = 2;          // 素材ブラウザ
        shell.SwitchTo("browser");
        shell.SwitchModeCommand.Execute("browser");
        Assert.True(shell.ExecuteShortcut("App.Mode.browser"));

        Assert.Equal(new[] { "browser", "browser", "browser", "browser" }, requested);
        Assert.Equal("player", shell.CurrentModeId);
        Assert.Empty(_player.Calls);
    }

    [Fact]
    public void U_SH_DK_06_次前のモードはパネルを飛ばして端で回る()
    {
        ShellViewModel shell = Create();
        Assert.True(shell.ExecuteShortcut("App.NextMode"));
        Assert.Equal("sequencer", shell.CurrentModeId);
        shell.ExecuteShortcut("App.NextMode");   // 次は素材ブラウザ（パネル）なので飛ばして先頭へ
        Assert.Equal("player", shell.CurrentModeId);
        shell.ExecuteShortcut("App.PreviousMode");  // 前は素材ブラウザ（パネル）なので飛ばしてシーケンサーへ
        Assert.Equal("sequencer", shell.CurrentModeId);
    }

    [Fact]
    public void U_SH_DK_07_モード画面が1つなら次前でも同じ画面()
    {
        ShellViewModel shell = Create(true, _player, _browser);
        shell.ExecuteShortcut("App.NextMode");
        Assert.Equal("player", shell.CurrentModeId);
        shell.ExecuteShortcut("App.PreviousMode");
        Assert.Equal("player", shell.CurrentModeId);
    }

    [Fact]
    public void U_SH_DK_08_パネルの表示状態に合わせてモードを動かす()
    {
        ShellViewModel shell = Create();
        Assert.False(shell.IsPanelVisible("browser"));

        Assert.True(shell.SetPanelVisible("browser", true));
        Assert.True(shell.IsPanelVisible("browser"));
        Assert.False(shell.SetPanelVisible("browser", true));    // 同じ状態
        Assert.True(shell.SetPanelVisible("browser", false));
        Assert.False(shell.IsPanelVisible("browser"));
        Assert.False(shell.SetPanelVisible("browser", false));   // 同じ状態
        Assert.Equal(new[] { "Activated", "Deactivated" }, _browser.Calls);

        // パネルでないモードは対象外（今のモードも変えない）
        Assert.False(shell.SetPanelVisible("sequencer", true));
        Assert.False(shell.IsPanelVisible("sequencer"));
        Assert.Equal("player", shell.CurrentModeId);
    }

    [Fact]
    public void U_SH_DK_09_パネルにフォーカスがあればモードのキーはパネルへ渡す()
    {
        ShellViewModel shell = Create();
        _player.Calls.Clear();

        Assert.False(shell.HandleKey(Key("Space"), "browser"));
        Assert.Equal(new[] { "Key:Space" }, _browser.Calls);
        Assert.Empty(_player.Calls);

        // パネルでない ID・null なら今のモード画面へ
        Assert.False(shell.HandleKey(Key("Space"), "sequencer"));
        Assert.False(shell.HandleKey(Key("Space"), null));
        Assert.False(shell.HandleKey(Key("Space")));
        Assert.Equal(new[] { "Key:Space", "Key:Space", "Key:Space" }, _player.Calls);
    }

    [Fact]
    public void U_SH_DK_10_パネルにフォーカスがあってもアプリのコマンドは動く()
    {
        ShellViewModel shell = Create();
        int settings = 0;
        shell.SettingsRequested += (_, _) => settings++;
        Assert.True(shell.HandleKey(Key("OemComma", ctrl: true), "browser"));
        Assert.Equal(1, settings);
        Assert.Contains("Key:OemComma", _browser.Calls);   // 先にパネルへ渡してから

        // パネルが処理したらアプリのコマンドは動かさない
        _browser.KeyHandler = _ => true;
        Assert.True(shell.HandleKey(Key("OemComma", ctrl: true), "browser"));
        Assert.Equal(1, settings);

        // 次のモードへ（Ctrl+Tab）もパネルを飛ばす
        _browser.KeyHandler = _ => false;
        Assert.True(shell.HandleKey(Key("Tab", ctrl: true), "browser"));
        Assert.Equal("sequencer", shell.CurrentModeId);
    }

    [Fact]
    public void U_SH_DK_11_パネルにフォーカスがあっても元に戻すは今のモード画面の履歴に効く()
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("sequencer");
        int value = 1;
        _seq.History.RecordChange("テスト", 0, 1, v => value = v);

        Assert.True(shell.HandleKey(Key("Z", ctrl: true), "browser"));
        Assert.Equal(0, value);

        // 戻すものがなくても（履歴を持つモードなので）キーは処理済みとする
        Assert.True(shell.HandleKey(Key("Z", ctrl: true), "browser"));
        Assert.Equal(0, value);

        // 離したときはパネルへ渡す
        Assert.False(shell.HandleKey(new KeyInput("Z", false, false, true, false, false), "browser"));
        Assert.Contains("Key:Z", _browser.Calls);
    }

    [Theory]
    [InlineData("<Layout/>", DockLayoutPlan.CurrentVersion, "<Layout/>")]
    [InlineData("<Layout/>", 0, null)]
    [InlineData(null, DockLayoutPlan.CurrentVersion, null)]
    public void U_SH_DK_12_保存した配置は版が同じときだけ使う(string? saved, int version, string? expected)
    {
        _settings.Sections[ModeIds.App] = new AppSettings { DockLayout = saved, DockLayoutVersion = version };
        ShellViewModel shell = Create();
        Assert.Equal(expected, shell.SavedDockLayout);
    }

    [Fact]
    public void U_SH_DK_13_終了時に配置を版と一緒に保存する()
    {
        ShellViewModel shell = Create();
        shell.Shutdown(null, "<Layout a='1'/>");
        var saved = (AppSettings)_settings.Sections[ModeIds.App];
        Assert.Equal("<Layout a='1'/>", saved.DockLayout);
        Assert.Equal(DockLayoutPlan.CurrentVersion, saved.DockLayoutVersion);
        Assert.Equal("player", saved.LastModeId);
    }

    [Fact]
    public void U_SH_DK_14_配置を渡さなければ前回の配置のまま()
    {
        _settings.Sections[ModeIds.App] = new AppSettings { DockLayout = "<Old/>", DockLayoutVersion = 7 };
        ShellViewModel shell = Create();
        shell.Shutdown(null);
        var saved = (AppSettings)_settings.Sections[ModeIds.App];
        Assert.Equal("<Old/>", saved.DockLayout);
        Assert.Equal(7, saved.DockLayoutVersion);
    }

    [Fact]
    public void U_SH_DK_15_配置を元に戻すの要求()
    {
        ShellViewModel shell = Create();
        int count = 0;
        shell.ResetLayoutRequested += (_, _) => count++;
        Assert.True(shell.ResetLayoutCommand.CanExecute(null));
        shell.ResetLayoutCommand.Execute(null);
        Assert.Equal(1, count);

        // 受け取り手がいなくても落ちない
        Create().ResetLayoutCommand.Execute(null);
        Create().SelectedIndex = 2;
    }
}
