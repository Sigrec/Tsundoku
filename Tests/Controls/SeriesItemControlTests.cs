using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsundoku.Controls;
using static Tsundoku.Models.Enums.SeriesDemographicModel;
using static Tsundoku.Models.Enums.SeriesFormatModel;
using static Tsundoku.Models.Enums.SeriesStatusModel;
using static Tsundoku.Models.Enums.TsundokuLanguageModel;

namespace Tsundoku.Tests.Controls;

/// <summary>Loads each card view's item control in a headless window to catch XAML and binding errors.</summary>
[TestFixture]
public class SeriesItemControlTests
{
    private static Series CreateSeries(bool favorite = false, uint cur = 4, uint max = 10)
    {
        Series series = new(
            Titles: new() { [TsundokuLanguage.Romaji] = "Test Series" },
            Staff: new() { [TsundokuLanguage.Romaji] = "Test Author" },
            Description: "A description.",
            Format: SeriesFormat.Manga,
            Status: SeriesStatus.Ongoing,
            Cover: "test.png",
            Link: new Uri("https://anilist.co/manga/1"),
            Genres: [],
            MaxVolumeCount: max,
            CurVolumeCount: cur,
            Rating: 8.5m,
            VolumesRead: 0,
            Value: 0,
            Demographic: SeriesDemographic.Shounen,
            CoverBitMap: null);
        series.IsFavorite = favorite;
        return series;
    }

    private static T Show<T>(T control, Series series) where T : SeriesItemControl
    {
        control.DataContext = series;
        control.Series = series;
        control.Language = TsundokuLanguage.Romaji;
        Window window = new() { Content = control, Width = 1400, Height = 400 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return control;
    }

    private static List<string> VisibleTexts(Control root) =>
        [.. root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).Select(t => t.Text!)];

    [AvaloniaTest]
    public void CompactCard_ShowsTitleStaffAndCount()
    {
        SeriesCompactCard card = Show(new SeriesCompactCard(), CreateSeries());

        List<string> texts = VisibleTexts(card);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(texts, Does.Contain("Test Series"));
            Assert.That(texts, Does.Contain("Test Author"));
            Assert.That(texts, Does.Contain("4 / 10"));
        }
    }

    [AvaloniaTest]
    public void CoverCard_LoadsAndShowsCountOnHoverPanel()
    {
        SeriesCoverCard card = Show(new SeriesCoverCard { Width = 170, Height = 255 }, CreateSeries());

        Assert.That(card.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text), Does.Contain("4 / 10"));
    }

    [AvaloniaTest]
    public void ListRow_ShowsRatingText()
    {
        SeriesListRow row = Show(new SeriesListRow(), CreateSeries());

        Assert.That(VisibleTexts(row), Does.Contain("8.5"));
    }

    [AvaloniaTest]
    public void ShelfBook_RemoveOnlyOnUsersShelves()
    {
        SeriesShelfBook book = Show(new SeriesShelfBook(), CreateSeries());
        Assert.That(book.CanRemove, Is.False);

        book.CustomShelf = new CustomShelf { Name = "Gifts" };

        Assert.That(book.CanRemove, Is.True);
    }

    [AvaloniaTest]
    public void Badges_FollowFavoriteSelectedAndComplete()
    {
        Series series = CreateSeries(favorite: true, cur: 10, max: 10);
        SeriesCoverCard card = Show(new SeriesCoverCard { Width = 170, Height = 255 }, series);

        List<Border> badges = [.. card.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("badge"))];
        Border selection = badges.Single(b => b.Classes.Contains("selection"));
        Border favorite = badges.Single(b => b.Classes.Contains("favorite"));
        Border complete = badges.Single(b => b.Classes.Contains("complete"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.IsVisible, Is.False);
            Assert.That(favorite.IsVisible, Is.True);
            Assert.That(complete.IsVisible, Is.True);
        }

        series.IsSelected = true;
        Dispatcher.UIThread.RunJobs();

        Assert.That(selection.IsVisible, Is.True);
    }
}
