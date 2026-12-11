using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace SidneyHarbour;

internal sealed class CardList : ItemsControl
{
    // Expose the actual controls on each card, including after the installed filter changes.
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
}
