using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace v2rayN.Views.SvoRay;

/// <summary>Small view helpers the Routing page and its editors share.</summary>
internal static class RoutingUi
{
    /// <summary>
    /// A list inside a scrolling page keeps the wheel only while it can scroll itself; at its
    /// top or bottom (or when it is short) the page scrolls, instead of the wheel doing nothing
    /// over the list.
    /// </summary>
    public static void ForwardWheel(ListBox list, ScrollViewer page)
    {
        list.PreviewMouseWheel += (_, e) =>
        {
            if (e.Handled)
            {
                return;
            }
            var own = FindChild<ScrollViewer>(list);
            var canScroll = own is not null && (e.Delta > 0
                ? own.VerticalOffset > 0
                : own.VerticalOffset < own.ScrollableHeight);
            if (canScroll)
            {
                return;
            }
            e.Handled = true;
            page.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
            {
                RoutedEvent = UIElement.MouseWheelEvent,
                Source = list
            });
        };
    }

    /// <summary>A menu in SvoRay's look, opened under a button.</summary>
    public static ContextMenu Menu(FrameworkElement owner)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = owner,
            Placement = PlacementMode.Bottom
        };
        if (Application.Current.TryFindResource("SvoRay.ContextMenu") is Style style)
        {
            menu.Style = style;
        }
        return menu;
    }

    public static MenuItem Item(ContextMenu menu, string header, Action action, bool enabled = true)
    {
        var item = new MenuItem { Header = header, IsEnabled = enabled };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
        return item;
    }

    public static void Caption(ContextMenu menu, string text)
    {
        var item = new MenuItem { Header = text };
        if (Application.Current.TryFindResource("SvoRay.MenuCaption") is Style style)
        {
            item.Style = style;
        }
        menu.Items.Add(item);
    }

    public static void Separator(ContextMenu menu)
    {
        var separator = new Separator();
        if (Application.Current.TryFindResource("SvoRay.MenuSeparator") is Style style)
        {
            separator.Style = style;
        }
        menu.Items.Add(separator);
    }

    public static T? FindChild<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found)
            {
                return found;
            }
            if (FindChild<T>(child) is { } deeper)
            {
                return deeper;
            }
        }
        return null;
    }
}
