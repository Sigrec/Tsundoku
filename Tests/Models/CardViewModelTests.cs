using System.Globalization;
using System.Text.Json.Nodes;
using Tsundoku.Converters;
using Tsundoku.Models.Enums;
using static Tsundoku.Models.Enums.SeriesDemographicModel;
using static Tsundoku.Models.Enums.SeriesFormatModel;
using static Tsundoku.Models.Enums.SeriesStatusModel;
using static Tsundoku.Models.Enums.TsundokuLanguageModel;

namespace Tsundoku.Tests.Models;

[TestFixture]
[Parallelizable(ParallelScope.All)]
public class CardViewModelTests
{
    #region Schema 7.0 migration

    private static JsonObject CreateV69UserData(string display = "Card") => new()
    {
        ["DataVersion"] = 6.9,
        ["UserName"] = "TestUser",
        ["Language"] = "Romaji",
        ["MainTheme"] = "Default",
        ["Display"] = display,
        ["Currency"] = "$",
        ["CollectionValue"] = "0",
        ["Region"] = "America",
        ["Memberships"] = new JsonObject(),
        ["SavedThemes"] = new JsonArray(),
        ["UserCollection"] = new JsonArray(),
        ["UserIcon"] = string.Empty,
    };

    [Test]
    public void V70Migration_AddsCardViewFields()
    {
        JsonObject userData = CreateV69UserData();

        User.UpdateSchemaVersion(userData, isImport: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(userData["Display"]!.GetValue<string>(), Is.EqualTo(nameof(CardViewMode.Standard)));
            Assert.That(userData["ShelfGrouping"]!.GetValue<string>(), Is.EqualTo(nameof(ShelfGrouping.Status)));
            Assert.That(userData["CoverCardWidth"]!.GetValue<double>(), Is.EqualTo(User.DefaultCoverCardWidth));
            Assert.That(userData["CustomShelves"]!.AsArray(), Is.Empty);
            Assert.That(userData["DataVersion"]!.GetValue<double>(), Is.EqualTo(Tsundoku.ViewModels.ViewModelBase.SCHEMA_VERSION));
        }
    }

    [Test]
    public void V70Migration_KeepsAValidDisplayValue()
    {
        JsonObject userData = CreateV69UserData(display: "Covers");

        User.UpdateSchemaVersion(userData, isImport: true);

        Assert.That(userData["Display"]!.GetValue<string>(), Is.EqualTo("Covers"));
    }

    [Test]
    public void V70Migration_RunTwice_KeepsExistingShelves()
    {
        JsonObject userData = CreateV69UserData();
        User.UpdateSchemaVersion(userData, isImport: true);
        userData["CustomShelves"]!.AsArray().Add(new JsonObject { ["Name"] = "Gifts" });

        User.UpdateSchemaVersion(userData, isImport: true);

        Assert.That(userData["CustomShelves"]!.AsArray(), Has.Count.EqualTo(1));
    }

    [Test]
    public void V71Migration_FlagsCoverRerender_WhenCollectionHasSeries()
    {
        JsonObject userData = CreateV69UserData();
        userData["UserCollection"]!.AsArray().Add(new JsonObject { ["Cover"] = "a.png" });

        User.UpdateSchemaVersion(userData, isImport: true);

        Assert.That(userData["CoverRerenderPending"]!.GetValue<bool>(), Is.True);
    }

    [Test]
    public void V71Migration_SkipsCoverRerender_ForEmptyCollection()
    {
        JsonObject userData = CreateV69UserData();

        User.UpdateSchemaVersion(userData, isImport: true);

        Assert.That(userData["CoverRerenderPending"]!.GetValue<bool>(), Is.False);
    }

    #endregion

    #region User.CardView

    [TestCase("Card", CardViewMode.Standard)]
    [TestCase("Default", CardViewMode.Standard)]
    [TestCase("", CardViewMode.Standard)]
    [TestCase("Compact", CardViewMode.Compact)]
    [TestCase("covers", CardViewMode.Covers)]
    [TestCase("List", CardViewMode.List)]
    [TestCase("Shelf", CardViewMode.Shelf)]
    public void CardView_ReadsDisplay(string display, CardViewMode expected)
    {
        User user = CreateUser();
        user.Display = display;

        Assert.That(user.CardView, Is.EqualTo(expected));
    }

    [Test]
    public void CardView_Set_StoresTheViewName()
    {
        User user = CreateUser();

        user.CardView = CardViewMode.List;

        Assert.That(user.Display, Is.EqualTo("List"));
    }

    #endregion

    #region Cover size

    [TestCase(170, 160)]
    [TestCase(175, 180)]
    [TestCase(120, 120)]
    [TestCase(260, 260)]
    [TestCase(50, 120)]
    [TestCase(400, 260)]
    [TestCase(131, 140)]
    public void SnapCoverCardWidth_ClampsAndRoundsToStep(double width, double expected) =>
        Assert.That(User.SnapCoverCardWidth(width), Is.EqualTo(expected));

    #endregion

    #region Series.IsComplete

    [TestCase(10u, 10u, true)]
    [TestCase(9u, 10u, false)]
    [TestCase(0u, 0u, false)]
    [TestCase(3u, 0u, false)]
    public void IsComplete_RequiresAKnownMaxThatIsReached(uint cur, uint max, bool expected)
    {
        Series series = CreateSeries(max, cur);

        Assert.That(series.IsComplete, Is.EqualTo(expected));
    }

    [Test]
    public void IsComplete_RaisesWhenTheLastVolumeIsAdded()
    {
        Series series = CreateSeries(max: 3, cur: 2);
        List<string?> raised = [];
        series.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        series.IncrementCurVolumeCount();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(series.IsComplete, Is.True);
            Assert.That(raised, Does.Contain(nameof(Series.IsComplete)));
        }
    }

    #endregion

    #region RatingTextConverter

    [TestCase(8.5, "8.5")]
    [TestCase(10, "10")]
    [TestCase(0, "0")]
    [TestCase(-1, "–")]
    public void RatingText_ShowsRatingOrDash(double rating, string expected)
    {
        object? text = RatingTextConverter.Instance.Convert((decimal)rating, typeof(string), null, CultureInfo.InvariantCulture);

        Assert.That(text, Is.EqualTo(expected));
    }

    #endregion

    #region ShelfGroup

    [Test]
    public void ShelfGroup_ReportsCountEmptyAndCustom()
    {
        CustomShelf shelf = new() { Name = "Gifts" };
        ShelfGroup empty = new("mine:gifts", "Gifts", string.Empty, [], shelf);
        ShelfGroup generated = new("smart:ongoing", "Ongoing", "Status==Ongoing", [CreateSeries(5, 1)], null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(empty.IsEmpty, Is.True);
            Assert.That(empty.IsCustom, Is.True);
            Assert.That(empty.HasSubtitle, Is.False);
            Assert.That(generated.Count, Is.EqualTo(1));
            Assert.That(generated.IsCustom, Is.False);
            Assert.That(generated.HasSubtitle, Is.True);
        }
    }

    [Test]
    public void ShelfGroup_UpdateFrom_KeepsItemsThatStay()
    {
        Series a = CreateSeries(5, 1), b = CreateSeries(5, 2), c = CreateSeries(5, 3), d = CreateSeries(5, 4);
        ShelfGroup shelf = new("status:Ongoing", "Ongoing", string.Empty, [a, b, c], null);
        List<System.Collections.Specialized.NotifyCollectionChangedAction> actions = [];
        shelf.Items.CollectionChanged += (_, e) => actions.Add(e.Action);

        shelf.UpdateFrom(new ShelfGroup("status:Ongoing", "Ongoing", string.Empty, [c, a, d], null));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shelf.Items, Is.EqualTo([c, a, d]));
            Assert.That(actions, Does.Not.Contain(System.Collections.Specialized.NotifyCollectionChangedAction.Reset));
            Assert.That(shelf.Count, Is.EqualTo(3));
        }
    }

    [Test]
    public void SyncInPlace_HandlesEmptyAndFullReplacement()
    {
        Series a = CreateSeries(5, 1), b = CreateSeries(5, 2);
        System.Collections.ObjectModel.ObservableCollection<Series> target = [a];

        ShelfGroup.SyncInPlace(target, [b]);
        Assert.That(target, Is.EqualTo([b]));

        ShelfGroup.SyncInPlace(target, []);
        Assert.That(target, Is.Empty);
    }

    #endregion

    private static User CreateUser() => new(
        "TestUser", TsundokuLanguage.Romaji, "Default", "Card", 7.0, "$", "0",
        default, [], [], []);

    private static Series CreateSeries(uint max, uint cur) => new(
        Titles: new() { [TsundokuLanguage.Romaji] = "Test" },
        Staff: new() { [TsundokuLanguage.Romaji] = "Author" },
        Description: string.Empty,
        Format: SeriesFormat.Manga,
        Status: SeriesStatus.Ongoing,
        Cover: "test.png",
        Link: new Uri("https://anilist.co/manga/1"),
        Genres: [],
        MaxVolumeCount: max,
        CurVolumeCount: cur,
        Rating: -1,
        VolumesRead: 0,
        Value: 0,
        Demographic: SeriesDemographic.Unknown,
        CoverBitMap: null);
}
