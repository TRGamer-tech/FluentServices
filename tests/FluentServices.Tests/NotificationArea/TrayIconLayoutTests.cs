using System.Drawing;
using FluentServices.NotificationArea;

namespace FluentServices.Tests.NotificationArea;

/// <summary>Where the badge goes on the notification area icon, at every size Windows shows it at.</summary>
public class TrayIconLayoutTests
{
    /// <summary>The sizes of a small icon at the display scalings Windows offers, 100 % to 400 %.</summary>
    private static readonly int[] SmallIconSizes = [16, 20, 24, 28, 32, 36, 40, 48, 56, 64];

    public static TheoryData<int> Sizes => new(SmallIconSizes);

    /// <summary>A badge for one digit and one for more than nine, at every size.</summary>
    public static TheoryData<int, string> Badges
    {
        get
        {
            var badges = new TheoryData<int, string>();
            foreach (int size in SmallIconSizes)
            {
                badges.Add(size, "7");
                badges.Add(size, "9+");
            }
            return badges;
        }
    }

    [Fact]
    public void ADigit_IsNinePixelsHigh_OnTheSmallestIcon()
    {
        Assert.Equal(9, TrayIconLayout.CountBadge(16, "7").Text.Height);
    }

    [Theory, MemberData(nameof(Sizes))]
    public void ADigit_GrowsWithTheIcon(int size)
    {
        int height = TrayIconLayout.CountBadge(size, "7").Text.Height;

        Assert.InRange(height, 9f * size / 16 - 1, 9f * size / 16 + 1);
    }

    [Theory, MemberData(nameof(Badges))]
    public void TheCount_StaysInsideTheIcon_AndItsTextInsideItsBadge(int size, string count)
    {
        CountBadge badge = TrayIconLayout.CountBadge(size, count);

        Assert.True(new Rectangle(0, 0, size, size).Contains(badge.Area), $"The badge is at {badge.Area}.");
        Assert.True(badge.Area.Contains(badge.Text), $"The text is at {badge.Text}, its badge at {badge.Area}.");
    }

    [Theory, MemberData(nameof(Sizes))]
    public void NinePlus_GetsAWiderBadgeThanADigit_InTheSameCorner(int size)
    {
        var corner = new Point(size, size);
        Rectangle digit = TrayIconLayout.CountBadge(size, "7").Area;
        Rectangle ninePlus = TrayIconLayout.CountBadge(size, "9+").Area;

        Assert.True(ninePlus.Width > digit.Width, $"9+ is at {ninePlus}, a digit at {digit}.");
        Assert.Equal(corner, new Point(digit.Right, digit.Bottom));
        Assert.Equal(corner, new Point(ninePlus.Right, ninePlus.Bottom));
    }
}
