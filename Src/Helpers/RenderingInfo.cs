using Avalonia.Controls;
using Avalonia.OpenGL;
using Avalonia.Rendering.Composition;

namespace Tsundoku.Helpers;

/// <summary>Reports whether the app is drawing on the GPU or has fallen back to software rendering.</summary>
public static class RenderingInfo
{
    /// <summary>
    /// Logs whether <paramref name="topLevel"/> renders with GPU acceleration. On Windows the app asks for
    /// Direct3D through ANGLE (OpenGL ES) first and only uses the CPU if that fails; an ANGLE context
    /// exposes OpenGL texture sharing, while software rendering doesn't.
    /// </summary>
    public static async Task LogBackendAsync(TopLevel topLevel)
    {
        Microsoft.Extensions.Logging.ILogger logger = AppLog.CreateLogger(nameof(RenderingInfo));
        Compositor? compositor = ElementComposition.GetElementVisual(topLevel)?.Compositor;
        if (compositor is null)
        {
            logger.RenderingBackendUnknown();
            return;
        }

        object? glSharing = await compositor.TryGetRenderInterfaceFeature(typeof(IOpenGlTextureSharingRenderInterfaceContextFeature));
        if (glSharing is not null)
        {
            logger.RenderingOnGpu();
        }
        else
        {
            logger.RenderingInSoftware();
        }
    }
}
