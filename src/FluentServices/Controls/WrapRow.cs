using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace FluentServices.Controls;

/// <summary>
/// Puts what is in it side by side, and goes on in another row where the width is used up: for
/// buttons in a dialog, which a narrow window would cut off otherwise. WinUI has no such panel.
/// </summary>
public sealed partial class WrapRow : Panel
{
    private const double Gap = 8;

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in Children) child.Measure(availableSize);
        return Place(availableSize.Width, arrange: false);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Place(finalSize.Width, arrange: true);
        return finalSize;
    }

    /// <returns>The room everything takes.</returns>
    private Size Place(double width, bool arrange)
    {
        double left = 0, top = 0, height = 0, widest = 0;
        foreach (UIElement child in Children)
        {
            // One that is collapsed gets no gap either.
            if (child.Visibility == Visibility.Collapsed) continue;

            Size size = child.DesiredSize;
            if (left > 0 && left + size.Width > width)
            {
                (left, top, height) = (0, top + height + Gap, 0);
            }
            if (arrange) child.Arrange(new Rect(left, top, size.Width, size.Height));
            widest = Math.Max(widest, left + size.Width);
            left += size.Width + Gap;
            height = Math.Max(height, size.Height);
        }
        return new Size(widest, top + height);
    }
}
