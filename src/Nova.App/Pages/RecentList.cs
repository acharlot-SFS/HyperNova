using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using Nova.Core.Data;

namespace Nova.App.Pages;

/// <summary>
/// A scrolling list that only builds the rows in view. Laying out a hundred rows of text takes
/// most of a second, which showed as a half-drawn window whenever the window was resized.
/// </summary>
internal sealed class RecentList : ItemsControl
{
    private readonly Func<HistoryEntry, UIElement> _row;

    public RecentList(Func<HistoryEntry, UIElement> row)
    {
        _row = row;
        Focusable = false;
        Template = (ControlTemplate)XamlReader.Parse(
            """
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                <ScrollViewer x:Name="Scroll" CanContentScroll="True" VerticalScrollBarVisibility="Auto" Focusable="False">
                    <!-- The margin keeps the rows clear of the scroll bar. -->
                    <ItemsPresenter Margin="0,0,8,0" />
                </ScrollViewer>
            </ControlTemplate>
            """);
        ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
        VirtualizingPanel.SetIsVirtualizing(this, true);
        VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Pixel);
    }

    private ScrollViewer? Scroll => Template.FindName("Scroll", this) as ScrollViewer;

    /// <summary>True when the list cannot scroll any further the way the wheel is turning.</summary>
    public bool AtEnd(MouseWheelEventArgs wheel) =>
        Scroll is not { } scroll ||
        (wheel.Delta > 0 ? scroll.VerticalOffset <= 0 : scroll.VerticalOffset >= scroll.ScrollableHeight);

    public void Show(IReadOnlyList<HistoryEntry> entries)
    {
        ItemsSource = entries;
        Scroll?.ScrollToTop();
    }

    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        base.PrepareContainerForItemOverride(element, item);
        ((ContentPresenter)element).Content = _row((HistoryEntry)item);
    }
}
