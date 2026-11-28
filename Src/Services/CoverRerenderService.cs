using Avalonia.Media.Imaging;
using Microsoft.Extensions.Logging;
using Tsundoku.Clients;
using Tsundoku.Helpers;
using Tsundoku.Models;
using static Tsundoku.Models.Enums.TsundokuLanguageModel;

namespace Tsundoku.Services;

/// <summary>
/// Re-downloads every non-custom cover from its original source (AniList or MangaDex) so it's saved at
/// the current cover resolution. Saved cover files are already downscaled, so a sharper cover needs
/// the original image. Runs once at startup after the 7.1 schema migration sets
/// <see cref="User.CoverRerenderPending"/>.
/// </summary>
public sealed class CoverRerenderService(
    IUserService userService,
    AniList aniList,
    MangaDex mangaDex,
    BitmapHelper bitmapHelper,
    ILogger<CoverRerenderService> logger)
{
    public bool IsPending => userService.GetCurrentUserSnapshot()?.CoverRerenderPending ?? false;

    /// <summary>Re-downloads the covers if a re-render is pending, reporting (done, total) as it goes.</summary>
    public async Task<CoverRerenderResult> RerenderPendingAsync(IProgress<(int Done, int Total)>? progress = null, CancellationToken cancellationToken = default)
    {
        if (!IsPending)
        {
            return new CoverRerenderResult(0, 0, 0, Completed: true);
        }

        IReadOnlyList<Series> collection = [.. userService.GetUserCollection()];
        List<Series> targets = [.. collection.Where(series => !series.IsCustomCover)];
        int skipped = collection.Count - targets.Count;
        int updated = 0;
        int failed = 0;
        logger.CoverRerenderStarted(targets.Count, skipped);

        for (int i = 0; i < targets.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report((i, targets.Count));
            Series series = targets[i];
            bool success = await Task.Run(() => RerenderCoverAsync(series), cancellationToken);
            if (success) updated++; else failed++;
        }
        progress?.Report((targets.Count, targets.Count));

        bool completed = targets.Count == 0 || updated > 0;
        if (completed)
        {
            userService.UpdateUser(user => user.CoverRerenderPending = false);
        }
        userService.SaveUserData();
        logger.CoverRerenderFinished(updated, failed, skipped, completed);
        return new CoverRerenderResult(updated, failed, skipped, completed);
    }

    /// <summary>
    /// Downloads a series' cover again if its file is missing, such as a series restored from the trash
    /// whose cover was cleaned up, and shows it once loaded. Returns false if it couldn't be fetched.
    /// </summary>
    public async Task<bool> RestoreMissingCoverAsync(Series series)
    {
        string title = series.Titles.TryGetValue(TsundokuLanguage.Romaji, out string? romaji) ? romaji : series.Cover;
        string coverPath = AppFileHelper.GetFullCoverPath(series.Cover);
        if (string.IsNullOrWhiteSpace(series.Cover) || File.Exists(coverPath))
        {
            return true;
        }

        try
        {
            string? url = IsWebUrl(series.CoverSourceUrl) ? series.CoverSourceUrl
                : series.IsCustomCover ? null
                : await ResolveCoverUrlAsync(series);
            if (string.IsNullOrWhiteSpace(url))
            {
                logger.CoverSourceNotFound(title);
                return false;
            }

            Bitmap? cover = await bitmapHelper.UpdateCoverFromUrlAsync(url, coverPath);
            if (cover is null)
            {
                logger.CoverDownloadFailed(title, url);
                return false;
            }

            series.CoverSourceUrl = url;
            series.UpdateCover(cover);
            logger.MissingCoverRestored(title);
            return true;
        }
        catch (Exception ex)
        {
            logger.CoverRerenderFailed(ex, title);
            return false;
        }
    }

    private async Task<bool> RerenderCoverAsync(Series series)
    {
        string title = series.Titles.TryGetValue(TsundokuLanguage.Romaji, out string? romaji) ? romaji : series.Cover;
        try
        {
            string? url = IsWebUrl(series.CoverSourceUrl) ? series.CoverSourceUrl : await ResolveCoverUrlAsync(series);
            if (string.IsNullOrWhiteSpace(url))
            {
                logger.CoverSourceNotFound(title);
                return false;
            }

            using Bitmap? cover = await bitmapHelper.UpdateCoverFromUrlAsync(url, AppFileHelper.GetFullCoverPath(series.Cover));
            if (cover is null)
            {
                logger.CoverDownloadFailed(title, url);
                return false;
            }

            series.CoverSourceUrl = url;
            return true;
        }
        catch (Exception ex)
        {
            logger.CoverRerenderFailed(ex, title);
            return false;
        }
    }

    private static bool IsWebUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    /// <summary>Looks up the original cover image URL for a series from the site it was added from.</summary>
    private async Task<string?> ResolveCoverUrlAsync(Series series)
    {
        string id = series.GetLinkId();
        string host = series.Link.Host;

        if (host.Contains("anilist", StringComparison.OrdinalIgnoreCase) && int.TryParse(id, out int aniListId))
        {
            using JsonDocument? doc = await aniList.GetSeriesByIDAsync(aniListId, series.Format, 1);
            return doc is not null
                && doc.RootElement.TryGetProperty("Media", out JsonElement media)
                && media.TryGetProperty("coverImage", out JsonElement coverImage)
                && coverImage.TryGetProperty("extraLarge", out JsonElement extraLarge)
                ? extraLarge.GetString()
                : null;
        }

        if (host.Contains("mangadex", StringComparison.OrdinalIgnoreCase))
        {
            using JsonDocument? doc = await mangaDex.GetSeriesByIdAsync(id);
            if (doc is null || !doc.RootElement.TryGetProperty("data", out JsonElement data))
            {
                return null;
            }
            if (data.ValueKind == JsonValueKind.Array)
            {
                if (data.GetArrayLength() == 0) return null;
                data = data[0];
            }

            string? coverId = null;
            if (data.TryGetProperty("relationships", out JsonElement relationships))
            {
                foreach (JsonElement relationship in relationships.EnumerateArray())
                {
                    if (relationship.TryGetProperty("type", out JsonElement type) && type.ValueEquals("cover_art")
                        && relationship.TryGetProperty("id", out JsonElement coverIdElement))
                    {
                        coverId = coverIdElement.GetString();
                        break;
                    }
                }
            }

            string title = series.Titles.TryGetValue(TsundokuLanguage.Romaji, out string? romaji) ? romaji : id;
            return await mangaDex.GetCoverLinkAsync(coverId, id, title);
        }

        return null;
    }
}
