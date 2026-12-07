using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;

namespace Novelsoul;

/// <summary>
/// Captures interface text that was built with the Chinese source strings and re-applies it on a
/// language change. Author text (editor, titles, card names, list rows) is never captured.
/// </summary>
public sealed class LocalizedWindow
{
    private enum SlotKind { Title, Content, Header, Text, ToolTip, AutomationName, AutomationHelp }

    private readonly record struct Slot(DependencyObject Target, SlotKind Kind, string Key);

    private readonly List<Slot> slots = new();
    private readonly List<Action> updates = new();
    private Window? window;

    public void Add(Action update) => updates.Add(update);

    public void Capture(Window owner)
    {
        window = owner;
        Walk(owner);
    }

    private void Walk(DependencyObject node)
    {
        switch (node)
        {
            case Window windowNode:
                Add(windowNode, SlotKind.Title, windowNode.Title);
                break;
            case MenuItem item when item.Header is string header:
                Add(item, SlotKind.Header, header);
                break;
            case TextBlock text:
                Add(text, SlotKind.Text, text.Text);
                break;
            case Label label when label.Content is string caption:
                Add(label, SlotKind.Content, caption);
                break;
            case Button button when button.Content is string caption:
                Add(button, SlotKind.Content, caption);
                break;
            case CheckBox check when check.Content is string caption:
                Add(check, SlotKind.Content, caption);
                break;
            case Expander expander when expander.Header is string header:
                Add(expander, SlotKind.Header, header);
                break;
        }

        if (node is FrameworkElement element)
        {
            if (element.ToolTip is string tip && !BindingOperations.IsDataBound(element, FrameworkElement.ToolTipProperty))
                Add(element, SlotKind.ToolTip, tip);
            if (AutomationProperties.GetName(element) is { Length: > 0 } name)
                Add(element, SlotKind.AutomationName, name);
            if (AutomationProperties.GetHelpText(element) is { Length: > 0 } help)
                Add(element, SlotKind.AutomationHelp, help);
        }

        // Generated rows and author fields are not part of the logical tree walk below the list,
        // and TextBox contents are never captured by design.
        foreach (object child in LogicalTreeHelper.GetChildren(node))
            if (child is DependencyObject dependency) Walk(dependency);
    }

    private void Add(DependencyObject target, SlotKind kind, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (Localization.TryKeyForChinese(text, out string key)) slots.Add(new Slot(target, kind, key));
    }

    public void Refresh()
    {
        if (window == null) return;
        foreach (var slot in slots)
        {
            string text = Localization.T(slot.Key);
            switch (slot.Kind)
            {
                case SlotKind.Title: ((Window)slot.Target).Title = text; break;
                case SlotKind.Content:
                    if (slot.Target is ContentControl content) content.Content = text;
                    break;
                case SlotKind.Header:
                    if (slot.Target is HeaderedContentControl headered) headered.Header = text;
                    else if (slot.Target is HeaderedItemsControl items) items.Header = text;
                    break;
                case SlotKind.Text: ((TextBlock)slot.Target).Text = text; break;
                case SlotKind.ToolTip: ((FrameworkElement)slot.Target).ToolTip = text; break;
                case SlotKind.AutomationName: AutomationProperties.SetName(slot.Target, text); break;
                case SlotKind.AutomationHelp: AutomationProperties.SetHelpText(slot.Target, text); break;
            }
        }
        foreach (var update in updates) update();
    }
}
