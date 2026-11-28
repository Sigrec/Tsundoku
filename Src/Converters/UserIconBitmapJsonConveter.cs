using Avalonia.Media.Imaging;

namespace Tsundoku.Converters;

public sealed class UserIconBitmapJsonConverter : JsonConverter<Bitmap>
{
    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();

    public override Bitmap? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string? base64String = reader.GetString();

        if (string.IsNullOrWhiteSpace(base64String))
        {
            _logger.Warn("Attempted to read null or empty Base64 string for Bitmap.");
            return null;
        }

        try
        {
            byte[] imageBytes = Convert.FromBase64String(base64String);
            using MemoryStream stream = new(imageBytes, writable: false);
            return Bitmap.DecodeToWidth(stream, USER_ICON_WIDTH * BITMAP_SCALE, BitmapInterpolationMode.HighQuality);
        }
        catch (FormatException ex)
        {
            _logger.Error(ex, "Failed to convert Base64 string to byte array (invalid format).");
            return null;
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to read and scale Bitmap from JSON (conversion or scaling error).");
            return null;
        }
    }

    public override void Write(Utf8JsonWriter writer, Bitmap value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
            _logger.Warn("Writing null Bitmap to JSON.");
            return;
        }

        try
        {
            // When writing, you usually want to serialize the *original* quality/size
            // unless you specifically want to save the scaled version.
            // Assuming you want to save the original for maximum fidelity.
            byte[]? pngBytes = BitmapConverter.BitmapToPngBytes(value);

            if (pngBytes is null)
            {
                writer.WriteNullValue();
                _logger.Error("Failed to convert Bitmap to PNG bytes for serialization.");
                return;
            }

            writer.WriteStringValue(Convert.ToBase64String(pngBytes));
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to write Bitmap to JSON as Base64 string.");
            writer.WriteNullValue();
        }
    }
}