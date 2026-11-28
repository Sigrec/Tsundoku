using Microsoft.Extensions.Logging;
using ILogger = Microsoft.Extensions.Logging.ILogger;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace Tsundoku.Services;

internal static partial class CoverRerenderLogging
{
    #region Re-render pass

    [LoggerMessage(Level = LogLevel.Information, Message = "Re-downloading {CoverCount} covers at full resolution ({CustomCount} custom covers skipped)")]
    public static partial void CoverRerenderStarted(this ILogger logger, int coverCount, int customCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Cover re-render finished: {Updated} updated, {Failed} failed, {Skipped} custom skipped, completed {Completed}")]
    public static partial void CoverRerenderFinished(this ILogger logger, int updated, int failed, int skipped, bool completed);

    #endregion

    #region Per cover

    [LoggerMessage(Level = LogLevel.Warning, Message = "No cover source found for \"{Title}\"; keeping its current cover")]
    public static partial void CoverSourceNotFound(this ILogger logger, string title);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cover download failed for \"{Title}\" from {Url}; keeping its current cover")]
    public static partial void CoverDownloadFailed(this ILogger logger, string title, string url);

    [LoggerMessage(Level = LogLevel.Information, Message = "Downloaded the missing cover for \"{Title}\" again")]
    public static partial void MissingCoverRestored(this ILogger logger, string title);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cover re-render failed for \"{Title}\"; keeping its current cover")]
    public static partial void CoverRerenderFailed(this ILogger logger, Exception ex, string title);

    #endregion
}
