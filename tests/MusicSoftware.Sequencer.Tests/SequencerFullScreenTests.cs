using MusicSoftware.Core.Modes;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>打ち込み欄の全画面表示（F11・Esc・ボタン）のテスト（U-Q-FS-xx）。</summary>
public sealed class SequencerFullScreenTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    public void Dispose() => _vm?.Dispose();

    private static KeyInput Key(string key, bool down = true) => new(key, down, false, false, false, false);

    private void AddNoteAndSelect()
    {
        Vm.Document.History.Execute(new AddNotesCommand(Vm.Document.SelectedTrack!, new[] { new NoteEvent(0, 480, 60, 100) }));
        Vm.PianoRoll.SelectAll();
        Assert.Single(Vm.PianoRoll.Selection);
    }


    [Fact]
    public void U_Q_FS_01_初期は全画面でない_切り替えで入って出る_変わったときだけ通知()
    {
        int count = 0;
        Vm.FullScreenChanged += (_, _) => count++;
        Assert.False(Vm.IsFullScreen);

        Assert.True(Vm.ToggleFullScreen());
        Assert.True(Vm.IsFullScreen);
        Assert.Equal(1, count);

        Assert.True(Vm.ToggleFullScreen());
        Assert.False(Vm.IsFullScreen);
        Assert.Equal(2, count);

        Vm.ExitFullScreen(); // 全画面でなければ何もしない
        Assert.Equal(2, count);
    }

    [Fact]
    public void U_Q_FS_02_ミキサー表示中は全画面にできない_ボタンも押せない()
    {
        Vm.IsMixerView = true;
        Assert.False(Vm.ToggleFullScreenCommand.CanExecute(null));
        Assert.False(Vm.ToggleFullScreen());
        Assert.False(Vm.IsFullScreen);
    }

    [Fact]
    public void U_Q_FS_03_ボタンの押せる条件_全画面中またはミキサー以外()
    {
        // 全画面でない・ミキサーでない → 押せる
        Assert.True(Vm.ToggleFullScreenCommand.CanExecute(null));

        // 全画面・ミキサーでない → 押せる（終えるため）
        Vm.ToggleFullScreenCommand.Execute(null);
        Assert.True(Vm.IsFullScreen);
        Assert.True(Vm.ToggleFullScreenCommand.CanExecute(null));

        // 全画面でない・ミキサー → 押せない（全画面・ミキサーの組は、ミキサーへ移ると全画面を終えるため起こらない）
        Vm.IsMixerView = true;
        Assert.False(Vm.IsFullScreen);
        Assert.False(Vm.ToggleFullScreenCommand.CanExecute(null));
    }

    [Fact]
    public void U_Q_FS_04_表示の切り替え_ステップ入力では全画面のまま_ミキサーへ移ると終える()
    {
        Vm.ToggleFullScreen();
        bool canExecuteRaised = false;
        Vm.ToggleFullScreenCommand.CanExecuteChanged += (_, _) => canExecuteRaised = true;

        Vm.IsStepView = true;
        Assert.True(Vm.IsFullScreen);
        Assert.True(canExecuteRaised);

        Vm.View = SequencerViewKind.PianoRoll;
        Assert.True(Vm.IsFullScreen);

        Vm.IsMixerView = true;
        Assert.False(Vm.IsFullScreen);
    }

    [Fact]
    public void U_Q_FS_05_終了ボタンで全画面を終える()
    {
        Vm.ToggleFullScreen();
        Vm.ExitFullScreenCommand.Execute(null);
        Assert.False(Vm.IsFullScreen);
    }

    [Fact]
    public void U_Q_FS_06_F11で切り替える_ミキサーでは処理しない_離したときは無視()
    {
        Assert.True(Vm.HandleKey(Key("F11")));
        Assert.True(Vm.IsFullScreen);
        Assert.False(Vm.HandleKey(Key("F11", down: false)));
        Assert.True(Vm.IsFullScreen);
        Assert.True(Vm.HandleKey(Key("F11")));
        Assert.False(Vm.IsFullScreen);

        Vm.IsMixerView = true;
        Assert.False(Vm.HandleKey(Key("F11")));
        Assert.False(Vm.IsFullScreen);
    }

    // Esc の判定 IsFullScreen && (IsStepView || 選んだ音が 0 個) の複数条件網羅

    [Fact]
    public void U_Q_FS_07_Esc_全画面でない_選んだ音を外すだけ()
    {
        AddNoteAndSelect();
        Assert.True(Vm.HandleKey(Key("Escape")));
        Assert.Empty(Vm.PianoRoll.Selection);
        Assert.False(Vm.IsFullScreen);
    }

    [Fact]
    public void U_Q_FS_08_Esc_全画面_ピアノロール_選んだ音あり_選択を外して全画面のまま()
    {
        AddNoteAndSelect();
        Vm.ToggleFullScreen();
        Assert.True(Vm.HandleKey(Key("Escape")));
        Assert.Empty(Vm.PianoRoll.Selection);
        Assert.True(Vm.IsFullScreen);

        // もう一度押すと、選んだ音がないので全画面を終える
        Assert.True(Vm.HandleKey(Key("Escape")));
        Assert.False(Vm.IsFullScreen);
    }

    [Fact]
    public void U_Q_FS_09_Esc_全画面_ピアノロール_選んだ音なし_全画面を終える()
    {
        Vm.ToggleFullScreen();
        Assert.True(Vm.HandleKey(Key("Escape")));
        Assert.False(Vm.IsFullScreen);
    }

    [Fact]
    public void U_Q_FS_10_Esc_全画面_ステップ入力_選んだ音ありでも全画面を終える()
    {
        AddNoteAndSelect();
        Vm.IsStepView = true;
        Vm.ToggleFullScreen();
        Assert.True(Vm.HandleKey(Key("Escape")));
        Assert.False(Vm.IsFullScreen);
        Assert.Single(Vm.PianoRoll.Selection); // 見えていない選択はそのまま
    }

    [Fact]
    public void U_Q_FS_11_Esc_全画面_ステップ入力_選んだ音なし_全画面を終える()
    {
        Vm.IsStepView = true;
        Vm.ToggleFullScreen();
        Assert.True(Vm.HandleKey(Key("Escape")));
        Assert.False(Vm.IsFullScreen);
    }

    [Fact]
    public void U_Q_FS_12_モードの窓口_全画面の状態と通知と終了をそのまま伝える()
    {
        var env = new TestEnvironment();
        using var module = (SequencerModule)SequencerMode.Create(env.CreateContext());
        IFullScreenMode fullScreen = module;
        int count = 0;
        EventHandler handler = (_, _) => count++;
        fullScreen.FullScreenChanged += handler;

        Assert.False(fullScreen.IsFullScreen);
        module.Sequencer.ToggleFullScreen();
        Assert.True(fullScreen.IsFullScreen);
        Assert.Equal(1, count);

        fullScreen.ExitFullScreen();
        Assert.False(fullScreen.IsFullScreen);
        Assert.Equal(2, count);

        fullScreen.FullScreenChanged -= handler;
        module.Sequencer.ToggleFullScreen();
        Assert.Equal(2, count);
    }
}
