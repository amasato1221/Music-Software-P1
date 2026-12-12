using Avalonia.Automation.Peers;
using Avalonia.Controls;
using MusicSoftware.Core.Accessibility;

namespace MusicSoftware.Shared.Avalonia.Automation;

/// <summary>
/// 自分で描く部品（ピアノロールなど）を読み上げソフトに見せる（WPF 版の NamedElementAutomationPeer と同じ）。
/// Control はそのままでは読み上げの対象にならないため、名前（指定がなければ既定の名前）を付けて出す。
/// </summary>
public sealed class NamedControlAutomationPeer : ControlAutomationPeer
{
    private readonly string _defaultName;

    /// <summary>作成する。</summary>
    /// <param name="owner">対象の部品</param>
    /// <param name="defaultName">AutomationProperties.Name の指定がないときの名前</param>
    public NamedControlAutomationPeer(Control owner, string defaultName)
        : base(owner)
    {
        _defaultName = defaultName;
    }

    /// <inheritdoc />
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;

    /// <inheritdoc />
    protected override string GetClassNameCore() => Owner.GetType().Name;

    /// <inheritdoc />
    protected override string GetNameCore() => AccessibleName.OrDefault(base.GetNameCore(), _defaultName);
}
