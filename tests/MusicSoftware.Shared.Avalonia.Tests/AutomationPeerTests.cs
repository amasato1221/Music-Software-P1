using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using MusicSoftware.Core.Accessibility;
using MusicSoftware.Shared.Avalonia.Automation;
using MusicSoftware.Shared.Avalonia.Controls;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>
/// 読み上げソフト用の部品（つまみ・自分で描く部品）のテスト（Issue #126）。
/// 名前の分岐（指定あり／なし）と、つまみの値の読み書きを確かめる。
/// </summary>
public class AutomationPeerTests
{
    [Fact]
    public void つまみはスライダーとして見え_名前の指定がなければつまみ() => Ui.Run(() =>
    {
        var knob = new KnobControl();
        AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(knob);
        Assert.IsType<KnobAutomationPeer>(peer);
        Assert.Equal(AutomationControlType.Slider, peer.GetAutomationControlType());
        Assert.Equal(nameof(KnobControl), peer.GetClassName());
        Assert.Equal(AccessibleName.Knob, peer.GetName());
    });

    [Fact]
    public void つまみの名前と値を読めて_値を変えられる() => Ui.Run(() =>
    {
        var knob = new KnobControl { Minimum = 0, Maximum = 2, Value = 0.5 };
        AutomationProperties.SetName(knob, "ポルタメント");
        var range = Assert.IsAssignableFrom<IRangeValueProvider>(ControlAutomationPeer.CreatePeerForElement(knob));
        Assert.Equal("ポルタメント", ControlAutomationPeer.CreatePeerForElement(knob).GetName());
        Assert.Equal((0.5, 0, 2), (range.Value, range.Minimum, range.Maximum));

        range.SetValue(1.5); // 読み上げソフトからの操作
        Assert.Equal(1.5, knob.Value);
    });

    [Fact]
    public void 自分で描く部品は既定の名前で見える() => Ui.Run(() =>
    {
        var control = new Border();
        var peer = new NamedControlAutomationPeer(control, AccessibleName.PianoRoll);
        Assert.Equal(AutomationControlType.Custom, peer.GetAutomationControlType());
        Assert.Equal(nameof(Border), peer.GetClassName());
        Assert.Equal(AccessibleName.PianoRoll, peer.GetName());
        Assert.True(peer.IsControlElement());

        AutomationProperties.SetName(control, "打ち込み欄");
        Assert.Equal("打ち込み欄", peer.GetName());
    });
}
