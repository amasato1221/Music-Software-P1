using System.ComponentModel;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>シェルの全画面表示（IFullScreenMode）のテスト（U-SH-FS-xx）。</summary>
public class ShellFullScreenTests
{
    private readonly FakeMode _player = new("player", 10);
    private readonly FakeFullScreenMode _seq = new("sequencer", 30);
    private readonly FakeFullScreenMode _other = new("other", 40);

    private ShellViewModel Create(bool initialize = true)
    {
        var shell = new ShellViewModel(
            new IModeModule[] { _player, _seq, _other }, new MemorySettingsStore(), new UpdateCoordinator(new FakeUpdateClient()),
            new ImmediateDispatcher(), new RecordingLogger(), "1.0.0");
        if (initialize)
        {
            shell.Initialize();
        }

        return shell;
    }

    private static List<string> Watch(INotifyPropertyChanged vm)
    {
        var names = new List<string>();
        vm.PropertyChanged += (_, e) => names.Add(e.PropertyName ?? string.Empty);
        return names;
    }

    [Fact]
    public void U_SH_FS_01_タブ未選択なら_モードが全画面でもfalse_通知もしない()
    {
        ShellViewModel shell = Create(initialize: false);
        List<string> changed = Watch(shell);
        _seq.SetFullScreen(true);
        Assert.False(shell.IsFullScreen);
        Assert.DoesNotContain(nameof(ShellViewModel.IsFullScreen), changed);
        Assert.False(shell.ExitFullScreen());
    }

    [Fact]
    public void U_SH_FS_02_対応していないモードの表示中はfalse()
    {
        ShellViewModel shell = Create();
        Assert.Equal("player", shell.CurrentModeId);
        Assert.False(shell.IsFullScreen);
        Assert.False(shell.ExitFullScreen());
    }

    [Fact]
    public void U_SH_FS_03_表示中のモードが全画面になると通知してtrue()
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("sequencer");
        Assert.False(shell.IsFullScreen);
        List<string> changed = Watch(shell);

        _seq.SetFullScreen(true);
        Assert.True(shell.IsFullScreen);
        Assert.Contains(nameof(ShellViewModel.IsFullScreen), changed);
    }

    [Fact]
    public void U_SH_FS_04_裏のモードの変化は通知しない()
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("sequencer");
        List<string> changed = Watch(shell);

        _other.SetFullScreen(true);
        Assert.False(shell.IsFullScreen);
        Assert.DoesNotContain(nameof(ShellViewModel.IsFullScreen), changed);
    }

    [Fact]
    public void U_SH_FS_05_全画面のまま別のモードへ切り替えると_前のモードの全画面を終える()
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("sequencer");
        _seq.SetFullScreen(true);
        List<string> changed = Watch(shell);

        shell.SwitchTo("player");
        Assert.Equal(1, _seq.ExitCount);
        Assert.False(_seq.IsFullScreen);
        Assert.False(shell.IsFullScreen);
        Assert.Contains(nameof(ShellViewModel.IsFullScreen), changed);
    }

    [Fact]
    public void U_SH_FS_06_全画面でないモードや対応していないモードからの切り替えでは終了を呼ばない()
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("sequencer"); // 対応していないモードから
        shell.SwitchTo("other");     // 対応しているが全画面でないモードから
        Assert.Equal(0, _seq.ExitCount);
        Assert.Equal(0, _other.ExitCount);
    }

    [Fact]
    public void U_SH_FS_07_ExitFullScreen_全画面ならモードの全画面を終えてtrue()
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("sequencer");
        _seq.SetFullScreen(true);

        Assert.True(shell.ExitFullScreen());
        Assert.Equal(1, _seq.ExitCount);
        Assert.False(shell.IsFullScreen);
        Assert.False(shell.ExitFullScreen());
        Assert.Equal(1, _seq.ExitCount);
    }

    [Fact]
    public void U_SH_FS_08_キー割り当て_全画面の切り替えはF11が初期値()
    {
        ShortcutCommand? command = Create().ShortcutCatalog.Find("Sequencer.FullScreen");
        Assert.NotNull(command);
        Assert.Equal(ModeIds.Sequencer, command.Scope);
        Assert.Equal(new KeyChord("F11"), Assert.Single(command.DefaultKeys));
    }

    /// <summary>全画面表示に対応した偽のモード。</summary>
    private sealed class FakeFullScreenMode(string id, int order) : IModeModule, IFullScreenMode
    {
        public event EventHandler? FullScreenChanged;

        public string Id => id;
        public string DisplayName => "名前" + id;
        public string Description => "説明" + id;
        public int Order => order;
        public bool IsAvailable => true;
        public object ViewModel { get; } = new object();
        public bool IsFullScreen { get; private set; }
        public int ExitCount { get; private set; }

        public void SetFullScreen(bool value)
        {
            IsFullScreen = value;
            FullScreenChanged?.Invoke(this, EventArgs.Empty);
        }

        public void ExitFullScreen()
        {
            ExitCount++;
            SetFullScreen(false);
        }

        public void OnActivated() { }
        public void OnDeactivated() { }
        public bool HandleKey(KeyInput key) => false;
        public Task<bool> CanCloseAsync() => Task.FromResult(true);
        public void SaveState() { }
        public void Dispose() { }
    }
}
