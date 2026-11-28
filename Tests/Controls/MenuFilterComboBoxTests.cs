using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Tsundoku.Tests.Controls;

/// <summary>Renders the filter row's dropdown style to check its title, placeholder, and selection show.</summary>
[TestFixture]
public class MenuFilterComboBoxTests
{
    private static ComboBox Show(ComboBox combo)
    {
        Assert.That(Avalonia.Application.Current!.TryFindResource("MenuFilterComboBox", out object? theme), Is.True);
        combo.Theme = (ControlTheme)theme!;
        Window window = new() { Content = combo, Width = 400, Height = 100 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return combo;
    }

    private static List<string> VisibleTexts(Control root) =>
        [.. root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).Select(t => t.Text!)];

    [AvaloniaTest]
    public void ShowsTitleAndPlaceholder_WhenNothingIsSelected()
    {
        ComboBox combo = Show(new ComboBox { Tag = "Filter", PlaceholderText = "All", ItemsSource = new[] { "Ongoing", "Finished" } });

        Assert.That(VisibleTexts(combo), Is.EqualTo(["Filter", "All"]));
    }

    [AvaloniaTest]
    public void ShowsTitleAndSelection_WhenAnItemIsSelected()
    {
        ComboBox combo = Show(new ComboBox { Tag = "Sort", ItemsSource = new[] { "Title", "Rating" }, SelectedIndex = 1 });

        Assert.That(VisibleTexts(combo), Is.EqualTo(["Sort", "Rating"]));
    }

    [AvaloniaTest]
    public void HidesTitle_WithoutTag()
    {
        ComboBox combo = Show(new ComboBox { ItemsSource = new[] { "Romaji" }, SelectedIndex = 0 });

        Assert.That(VisibleTexts(combo), Is.EqualTo(["Romaji"]));
    }
}
