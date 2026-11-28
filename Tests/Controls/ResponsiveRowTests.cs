using Avalonia.Controls;
using Avalonia.Threading;
using Tsundoku.Controls;

namespace Tsundoku.Tests.Controls;

[TestFixture]
public class ResponsiveRowTests
{
    private static (ResponsiveRow Row, Border Left, Border Right) Show(double width)
    {
        Border left = new() { Width = 300, Height = 34 };
        Border right = new() { Width = 200, Height = 34 };
        ResponsiveRow row = new() { MinGap = 16, LineSpacing = 8, Children = { left, right } };
        Window window = new() { Content = row, Width = width, Height = 200 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (row, left, right);
    }

    [AvaloniaTest]
    public void WideEnough_KeepsOneLine_WithRightGroupAtTheRightEdge()
    {
        (ResponsiveRow row, Border left, Border right) = Show(800);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.IsWrapped, Is.False);
            Assert.That(right.Bounds.Y, Is.EqualTo(left.Bounds.Y));
            Assert.That(right.Bounds.Right, Is.EqualTo(row.Bounds.Width).Within(0.5));
        }
    }

    [AvaloniaTest]
    public void ExactlyMinGap_StillFitsOnOneLine()
    {
        (ResponsiveRow row, _, _) = Show(300 + 16 + 200);

        Assert.That(row.IsWrapped, Is.False);
    }

    [AvaloniaTest]
    public void TooNarrow_WrapsRightGroupBelowLeft()
    {
        (ResponsiveRow row, Border left, Border right) = Show(450);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.IsWrapped, Is.True);
            Assert.That(right.Bounds.Y, Is.EqualTo(left.Bounds.Bottom + 8).Within(0.5));
            Assert.That(right.Bounds.X, Is.EqualTo(0).Within(0.5));
            Assert.That(row.DesiredSize.Height, Is.EqualTo(34 + 8 + 34).Within(0.5));
        }
    }
}
