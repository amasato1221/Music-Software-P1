using System.Windows;
using System.Windows.Automation.Peers;
using MusicSoftware.Core.Accessibility;

namespace MusicSoftware.Shared.Wpf.Automation;

/// <summary>
/// 自分で描く部品（ピアノロールなど）を読み上げソフトに見せる。
/// FrameworkElement はそのままでは読み上げの対象にならないため、名前（指定がなければ既定の名前）を付けて出す。
/// </summary>
public sealed class NamedElementAutomationPeer : FrameworkElementAutomationPeer
{
    private readonly string _defaultName;

    /// <summary>作成する。</summary>
    /// <param name="owner">対象の部品</param>
    /// <param name="defaultName">AutomationProperties.Name の指定がないときの名前</param>
    public NamedElementAutomationPeer(FrameworkElement owner, string defaultName)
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
