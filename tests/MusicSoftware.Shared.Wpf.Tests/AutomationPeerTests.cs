using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using MusicSoftware.Core.Accessibility;
using MusicSoftware.Shared.Wpf.Automation;
using MusicSoftware.Shared.Wpf.Controls;

namespace MusicSoftware.Shared.Wpf.Tests;

/// <summary>
/// 読み上げソフト用の部品（つまみ・自分で描く部品）のテスト（Issue #126、Mac 用の版と同じ内容）。
/// 名前の分岐（指定あり／なし）と、つまみの値の読み書きを確かめる。
/// </summary>
public class AutomationPeerTests
{
    [Fact]
    public void つまみはスライダーとして見え_名前の指定がなければつまみ() => Sta.Run(() =>
    {
        var knob = new KnobControl();
        AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(knob);
        Assert.IsType<KnobAutomationPeer>(peer);
        Assert.Equal(AutomationControlType.Slider, peer.GetAutomationControlType());
        Assert.Equal(nameof(KnobControl), peer.GetClassName());
        Assert.Equal(AccessibleName.Knob, peer.GetName());
    });

    [Fact]
    public void つまみの名前と値を読めて_値を変えられる() => Sta.Run(() =>
    {
        var knob = new KnobControl { Minimum = 0, Maximum = 2, Value = 0.5 };
        AutomationProperties.SetName(knob, "ポルタメント");
        AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(knob);
        Assert.Equal("ポルタメント", peer.GetName());
        var range = Assert.IsAssignableFrom<IRangeValueProvider>(peer.GetPattern(PatternInterface.RangeValue));
        Assert.Equal((0.5, 0.0, 2.0), (range.Value, range.Minimum, range.Maximum));

        range.SetValue(1.5); // 読み上げソフトからの操作
        Assert.Equal(1.5, knob.Value);
    });

    [Fact]
    public void 自分で描く部品は既定の名前で見える() => Sta.Run(() =>
    {
        var element = new Border();
        var peer = new NamedElementAutomationPeer(element, AccessibleName.PianoRoll);
        Assert.Equal(AutomationControlType.Custom, peer.GetAutomationControlType());
        Assert.Equal(nameof(Border), peer.GetClassName());
        Assert.Equal(AccessibleName.PianoRoll, peer.GetName());

        AutomationProperties.SetName(element, "打ち込み欄");
        Assert.Equal("打ち込み欄", peer.GetName());
    });
}
