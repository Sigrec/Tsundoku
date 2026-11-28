using Tsundoku.Services;

namespace Tsundoku.Tests.Services;

[TestFixture]
[Parallelizable(ParallelScope.All)]
public class CoverCleanupTests
{
    private static readonly string[] _coverFiles =
    [
        Path.Combine("Covers", "Kept_MANGA.png"),
        Path.Combine("Covers", "Trashed_MANGA.png"),
        Path.Combine("Covers", "Orphan_MANGA.png"),
    ];

    [Test]
    public void FindOrphanedCoverFiles_KeepsCoversOfTrashedSeries()
    {
        List<string> orphans = [.. UserService.FindOrphanedCoverFiles(_coverFiles, ["Kept_MANGA.png", "Trashed_MANGA.png"])];

        Assert.That(orphans, Is.EqualTo([Path.Combine("Covers", "Orphan_MANGA.png")]));
    }

    [Test]
    public void FindOrphanedCoverFiles_WithoutTrashedCover_RecyclesIt()
    {
        List<string> orphans = [.. UserService.FindOrphanedCoverFiles(_coverFiles, ["Kept_MANGA.png"])];

        Assert.That(orphans, Is.EquivalentTo([Path.Combine("Covers", "Trashed_MANGA.png"), Path.Combine("Covers", "Orphan_MANGA.png")]));
    }

    [Test]
    public void FindOrphanedCoverFiles_MatchesNamesIgnoringCase_AndIgnoresBlankCovers()
    {
        List<string> orphans = [.. UserService.FindOrphanedCoverFiles(_coverFiles, ["kept_manga.PNG", "trashed_manga.png", "", "  "])];

        Assert.That(orphans, Is.EqualTo([Path.Combine("Covers", "Orphan_MANGA.png")]));
    }
}
