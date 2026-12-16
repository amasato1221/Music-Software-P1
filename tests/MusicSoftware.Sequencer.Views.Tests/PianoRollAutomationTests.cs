using System.Windows.Automation.Peers;
using MusicSoftware.Sequencer.Views.Controls;

namespace MusicSoftware.Sequencer.Views.Tests;

/// <summary>ピアノロールが読み上げソフトに名前つきで見えることのテスト（Issue #126）。WPF は STA スレッドで動かす。</summary>
public class PianoRollAutomationTests
{
    [Fact]
    public void 読み上げソフトにはピアノロールという名前で見える()
    {
        (string? Name, AutomationControlType Type)? result = null;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(new PianoRollControl());
                result = (peer.GetName(), peer.GetAutomationControlType());
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
        Assert.Equal(("ピアノロール", AutomationControlType.Custom), result);
    }
}
