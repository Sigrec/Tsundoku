using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Tsundoku.Controls;

namespace Tsundoku.Tests.Controls;

[TestFixture]
public class TrimmedTextToolTipTests
{
    private static TextBlock Show(string text, double width)
    {
        TextBlock textBlock = new() { Text = text, Width = width, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 14 };
        Window window = new() { Content = textBlock, Width = 800, Height = 100 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return textBlock;
    }

    [AvaloniaTest]
    public void IsTrimmed_LongTextInNarrowBlock_IsTrue() =>
        Assert.That(TrimmedTextToolTip.IsTrimmed(Show("A Very Long Series Title That Will Not Fit", 80)), Is.True);

    [AvaloniaTest]
    public void IsTrimmed_ShortTextInWideBlock_IsFalse() =>
        Assert.That(TrimmedTextToolTip.IsTrimmed(Show("Short", 600)), Is.False);
}
