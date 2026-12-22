using System.Drawing;

namespace FluentServices.NotificationArea;

/// <summary>The badge with the number of pinned services that are not running, and the box its text is scaled into.</summary>
/// <param name="Area">With half discs for its ends: a disc where it is as wide as high.</param>
internal sealed record CountBadge(Rectangle Area, Rectangle Text);

/// <summary>
/// Where the badge goes on a notification area icon of a given size: into the bottom right corner.
/// It is laid out for the smallest icon, 16 pixels, where a digit has to be 9 pixels high to be
/// read, and grows with the icon. Its edges are whole pixels, which keeps them sharp.
/// </summary>
internal static class TrayIconLayout
{
    // In pixels of the smallest icon.
    private const float BadgeHeight = 11;

    /// <param name="text">A digit, or "9+".</param>
    public static CountBadge CountBadge(int size, string text)
    {
        int height = Round(BadgeHeight * size / 16f);
        // Two characters need the whole width.
        var area = text.Length == 1
            ? new Rectangle(size - height, size - height, height, height)
            : new Rectangle(0, size - height, size, height);
        int padding = Round(height / BadgeHeight); // a pixel on the smallest icon
        return new(area, Rectangle.Inflate(area, -padding, -padding));
    }

    private static int Round(float value) => (int)MathF.Round(value, MidpointRounding.AwayFromZero);
}
