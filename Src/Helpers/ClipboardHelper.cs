namespace Tsundoku.Helpers;

public static class ClipboardHelper
{
    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();

    public static async Task CopyToClipboardAsync(string text)
    {
        try
        {
            _logger.Info("Copying {Text} to Clipboard", text);
            await TextCopy.ClipboardService.SetTextAsync(text);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to copy text to clipboard");
        }
    }
}
