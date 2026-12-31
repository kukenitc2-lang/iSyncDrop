using System.Drawing;
using System.Drawing.Imaging;

namespace iSyncDrop.Services;

/// <summary>
/// Detects JPEGs that iOS Photos / AppleJPEG renders blurry or fails to decode properly
/// (for example FFmpeg Lavc MJPEG's non-standard 1x2/1x2/1x2 sampling factors, CMYK JPEGs,
/// or non-JPEG bytes saved with a .jpg extension) and normalizes only those files to a
/// standard Baseline sRGB 4:2:0 JPEG (Quality 95, full original resolution) in a temp file.
/// Standard JPEGs are never re-encoded and are sent byte-for-byte untouched.
/// </summary>
public static class ImageCompat
{
    static readonly ImageCodecInfo? JpegCodec = ImageCodecInfo.GetImageEncoders()
        .FirstOrDefault(c => string.Equals(c.MimeType, "image/jpeg", StringComparison.OrdinalIgnoreCase));

    public static bool NeedsIosJpegFix(string path)
    {
        var ext = Path.GetExtension(path);
        if (!ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) &&
            !ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase))
            return false;

        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            byte[] buf = new byte[(int)Math.Min(fs.Length, 65536)];
            int len = fs.Read(buf, 0, buf.Length);
            if (len < 16) return false;

            // Misnamed non-JPEG file (e.g. PNG/BMP/GIF saved as .jpg)
            if (buf[0] != 0xFF || buf[1] != 0xD8) return true;

            int i = 2;
            while (i + 4 <= len)
            {
                if (buf[i] != 0xFF) return false;
                while (i < len && buf[i] == 0xFF) i++;
                if (i >= len) return false;
                byte marker = buf[i++];
                if (marker is 0xD8 or 0xD9 or 0xDA) break;
                if (i + 2 > len) return false;
                int segLen = (buf[i] << 8) | buf[i + 1];
                if (segLen < 2 || i + segLen > len) return false;

                // SOF0 (Baseline), SOF1 (Extended), SOF2 (Progressive)
                if (marker is 0xC0 or 0xC1 or 0xC2)
                {
                    if (segLen < 8) return true;
                    int comps = buf[i + 7];
                    // CMYK (4 components) or unusual component count
                    if (comps == 4) return true;
                    if (comps == 1) return false; // grayscale is fine
                    if (comps != 3 || segLen < 8 + comps * 3) return true;

                    int h0 = buf[i + 9] >> 4, v0 = buf[i + 9] & 0x0F;
                    int h1 = buf[i + 12] >> 4, v1 = buf[i + 12] & 0x0F;
                    int h2 = buf[i + 15] >> 4, v2 = buf[i + 15] & 0x0F;

                    // Standard AppleJPEG-friendly 3-component sampling factors:
                    // 4:2:0 => (2,2),(1,1),(1,1)
                    // 4:2:2 => (2,1),(1,1),(1,1)
                    // 4:4:4 => (1,1),(1,1),(1,1)
                    bool standard = h1 == 1 && v1 == 1 && h2 == 1 && v2 == 1 &&
                        ((h0 == 2 && v0 == 2) || (h0 == 2 && v0 == 1) || (h0 == 1 && v0 == 1));
                    return !standard;
                }

                i += segLen;
            }
            return false;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    static void ApplyExifOrientation(Image img)
    {
        const int OrientationId = 0x0112;
        if (!img.PropertyIdList.Contains(OrientationId)) return;
        try
        {
            var prop = img.GetPropertyItem(OrientationId);
            if (prop?.Value == null || prop.Value.Length < 2) return;
            int orient = BitConverter.ToUInt16(prop.Value, 0);
            var flip = orient switch
            {
                2 => RotateFlipType.RotateNoneFlipX,
                3 => RotateFlipType.Rotate180FlipNone,
                4 => RotateFlipType.Rotate180FlipX,
                5 => RotateFlipType.Rotate90FlipX,
                6 => RotateFlipType.Rotate90FlipNone,
                7 => RotateFlipType.Rotate270FlipX,
                8 => RotateFlipType.Rotate270FlipNone,
                _ => RotateFlipType.RotateNoneFlipNone
            };
            if (flip != RotateFlipType.RotateNoneFlipNone) img.RotateFlip(flip);
            img.RemovePropertyItem(OrientationId);
        }
        catch (Exception) { }
    }

    /// <summary>
    /// Returns a normalized temp JPEG path if the source JPEG uses non-standard encoding for iOS,
    /// or null if the original file should be sent untouched. Caller must delete the returned temp file.
    /// </summary>
    public static string? NormalizeForIosIfNeeded(string sourcePath)
    {
        if (JpegCodec == null || !NeedsIosJpegFix(sourcePath)) return null;
        string temp = Path.Combine(Path.GetTempPath(), $"iSyncDrop_img_{Guid.NewGuid():N}.jpg");
        try
        {
            using var img = Image.FromFile(sourcePath);
            ApplyExifOrientation(img);
            using var ep = new EncoderParameters(1);
            ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 95L);
            img.Save(temp, JpegCodec, ep);
            return File.Exists(temp) && new FileInfo(temp).Length > 0 ? temp : null;
        }
        catch (Exception)
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { }
            return null;
        }
    }
}
