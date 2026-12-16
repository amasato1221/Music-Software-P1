using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// 入力補助パネル（コード・キー・番号で入力・コードトラック・自動伴奏を右に寄せたパネル）の開閉のテスト（U-Q-AP-xx、Issue #128）。
/// 表示の条件 IsAssistPanelVisible = 開いている ∧ ¬全画面 は、複数条件網羅（4通り）で確かめる。
/// </summary>
public sealed class SequencerAssistPanelTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    public void Dispose() => _vm?.Dispose();

    private List<string?> RecordChanges()
    {
        var names = new List<string?>();
        Vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        return names;
    }

    [Fact]
    public void U_Q_AP_01_初期は閉じていて表示しない_つまみの矢印は開く向き()
    {
        Assert.False(Vm.IsAssistPanelOpen);
        Assert.False(Vm.IsAssistPanelVisible);
        Assert.Equal("◀", Vm.AssistPanelArrow);
    }

    [Theory]
    // 開いている, 全画面, 表示するか（複数条件網羅：4通り）
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    public void U_Q_AP_02_開いていて全画面でないときだけ表示する(bool open, bool fullScreen, bool expected)
    {
        Vm.IsAssistPanelOpen = open;
        if (fullScreen)
        {
            Assert.True(Vm.ToggleFullScreen());
        }

        Assert.Equal(fullScreen, Vm.IsFullScreen);
        Assert.Equal(expected, Vm.IsAssistPanelVisible);
    }

    [Fact]
    public void U_Q_AP_03_開閉を変えると表示とつまみの矢印の変更を通知する()
    {
        List<string?> names = RecordChanges();

        Vm.IsAssistPanelOpen = true;

        Assert.Equal(
            new[] { nameof(SequencerViewModel.IsAssistPanelOpen), nameof(SequencerViewModel.IsAssistPanelVisible), nameof(SequencerViewModel.AssistPanelArrow) },
            names);
        Assert.Equal("▶", Vm.AssistPanelArrow);
    }

    [Fact]
    public void U_Q_AP_04_同じ値を入れても通知しない()
    {
        Vm.IsAssistPanelOpen = true;
        List<string?> names = RecordChanges();

        Vm.IsAssistPanelOpen = true;

        Assert.Empty(names);
        Assert.True(Vm.IsAssistPanelOpen);
    }

    [Fact]
    public void U_Q_AP_05_全画面の出入りで表示の変更を通知し_開閉の状態は残す()
    {
        Vm.IsAssistPanelOpen = true;
        List<string?> names = RecordChanges();

        Assert.True(Vm.ToggleFullScreen());
        Assert.Contains(nameof(SequencerViewModel.IsAssistPanelVisible), names);
        Assert.False(Vm.IsAssistPanelVisible);
        Assert.True(Vm.IsAssistPanelOpen);

        names.Clear();
        Vm.ExitFullScreen();
        Assert.Contains(nameof(SequencerViewModel.IsAssistPanelVisible), names);
        Assert.True(Vm.IsAssistPanelVisible);
    }

    [Fact]
    public void U_Q_AP_06_開閉ボタンのコマンドで開いて閉じる()
    {
        Assert.True(Vm.ToggleAssistPanelCommand.CanExecute(null));

        Vm.ToggleAssistPanelCommand.Execute(null);
        Assert.True(Vm.IsAssistPanelOpen);

        Vm.ToggleAssistPanelCommand.Execute(null);
        Assert.False(Vm.IsAssistPanelOpen);
    }
}
