using Microsoft.Extensions.Logging;
using ILogger = Microsoft.Extensions.Logging.ILogger;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace Tsundoku.Helpers;

internal static partial class RenderingInfoLogging
{
    #region Rendering backend

    [LoggerMessage(Level = LogLevel.Information, Message = "Rendering with GPU acceleration (Direct3D via ANGLE)")]
    public static partial void RenderingOnGpu(this ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rendering in software on the CPU; GPU acceleration is unavailable, so covers and scrolling will be slower")]
    public static partial void RenderingInSoftware(this ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Couldn't determine the rendering backend")]
    public static partial void RenderingBackendUnknown(this ILogger logger);

    #endregion
}
