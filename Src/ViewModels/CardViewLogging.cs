using Microsoft.Extensions.Logging;
using ILogger = Microsoft.Extensions.Logging.ILogger;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace Tsundoku.ViewModels;

internal static partial class CardViewLogging
{
    #region View

    [LoggerMessage(Level = LogLevel.Information, Message = "Card view changed to {View}")]
    public static partial void CardViewChanged(this ILogger logger, string view);

    [LoggerMessage(Level = LogLevel.Information, Message = "Shelf view grouping changed to {Grouping}")]
    public static partial void ShelfGroupingChanged(this ILogger logger, string grouping);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Smart shelf \"{ShelfName}\" has a filter that couldn't be read: {Query}")]
    public static partial void SmartShelfQueryInvalid(this ILogger logger, string shelfName, string query);

    #endregion

    #region Custom shelves

    [LoggerMessage(Level = LogLevel.Information, Message = "Created shelf \"{ShelfName}\" with {SeriesCount} series")]
    public static partial void CustomShelfCreated(this ILogger logger, string shelfName, int seriesCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Renamed shelf \"{OldName}\" to \"{NewName}\"")]
    public static partial void CustomShelfRenamed(this ILogger logger, string oldName, string newName);

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted shelf \"{ShelfName}\"")]
    public static partial void CustomShelfDeleted(this ILogger logger, string shelfName);

    [LoggerMessage(Level = LogLevel.Information, Message = "Added {AddedCount} series to shelf \"{ShelfName}\"")]
    public static partial void CustomShelfSeriesAdded(this ILogger logger, string shelfName, int addedCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Removed {RemovedCount} series from shelf \"{ShelfName}\"")]
    public static partial void CustomShelfSeriesRemoved(this ILogger logger, string shelfName, int removedCount);

    #endregion
}
