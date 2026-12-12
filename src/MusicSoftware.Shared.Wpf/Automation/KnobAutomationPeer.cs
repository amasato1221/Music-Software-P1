using System.Windows.Automation.Peers;
using MusicSoftware.Core.Accessibility;
using MusicSoftware.Shared.Wpf.Controls;

namespace MusicSoftware.Shared.Wpf.Automation;

/// <summary>
/// つまみを読み上げソフトに「スライダー」として見せる（名前と今の値・範囲を読める。値の変更も受け付ける）。
/// 名前は AutomationProperties.Name、指定がなければ「つまみ」。
/// </summary>
public sealed class KnobAutomationPeer : RangeBaseAutomationPeer
{
    /// <summary>作成する。</summary>
    public KnobAutomationPeer(KnobControl owner)
        : base(owner)
    {
    }

    /// <inheritdoc />
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;

    /// <inheritdoc />
    protected override string GetClassNameCore() => nameof(KnobControl);

    /// <inheritdoc />
    protected override string GetNameCore() => AccessibleName.OrDefault(base.GetNameCore(), AccessibleName.Knob);
}
