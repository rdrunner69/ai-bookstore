using System.Buffers.Binary;
using System.Runtime.InteropServices;
using AIBookstore.Application.Pictures;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace AIBookstore.Infrastructure.Pictures;

/// <summary>
/// Checks an upload and builds a new image from its pixels (order-design.md section 3.3).
/// Everything happens in memory. It fails closed, and only closed reason codes are logged.
/// Register as a singleton: the limit of concurrent decodes belongs to the instance.
/// </summary>
public sealed class SkiaPictureProcessor : IPictureProcessor
{
    private const int JpegQuality = 92;

    private static ReadOnlySpan<byte> JpegMagic => [0xFF, 0xD8, 0xFF];
    private static ReadOnlySpan<byte> PngMagic => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly SemaphoreSlim _decodes = new(PictureLimits.MaxConcurrentDecodes);
    private readonly ILogger<SkiaPictureProcessor> logger;
    private readonly Func<byte[], SKEncodedImageFormat, PictureResult> _reencode;

    public SkiaPictureProcessor(ILogger<SkiaPictureProcessor> logger) : this(logger, Reencode)
    {
    }

    /// <summary>For tests: failures of the decoder that no upload can bring about on demand.</summary>
    internal SkiaPictureProcessor(
        ILogger<SkiaPictureProcessor> logger, Func<byte[], SKEncodedImageFormat, PictureResult> reencode)
    {
        this.logger = logger;
        _reencode = reencode;
    }

    public async Task<PictureResult> ProcessAsync(Stream upload, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var result = await CheckAndEncodeAsync(upload, ct);
        if (result.Rejection is { } reason) logger.LogInformation("PictureRejected {Reason}", reason);
        return result;
    }

    private async Task<PictureResult> CheckAndEncodeAsync(Stream upload, CancellationToken ct)
    {
        var bytes = await ReadLimitedAsync(upload, ct);
        if (bytes is null) return PictureResult.Rejected(PictureRejection.TooLarge);
        if (bytes.Length == 0) return PictureResult.Rejected(PictureRejection.Empty);

        SKEncodedImageFormat format;
        if (bytes.AsSpan().StartsWith(JpegMagic)) format = SKEncodedImageFormat.Jpeg;
        else if (bytes.AsSpan().StartsWith(PngMagic)) format = SKEncodedImageFormat.Png;
        else return PictureResult.Rejected(PictureRejection.UnsupportedType);

        // The size comes from the header, before any pixel memory exists.
        var size = format == SKEncodedImageFormat.Png ? PngSize(bytes) : JpegSize(bytes);
        if (size is not { } header) return PictureResult.Rejected(PictureRejection.Corrupt);
        if (CheckSize(header.Width, header.Height) is { } refused) return PictureResult.Rejected(refused);

        await _decodes.WaitAsync(ct);
        try
        {
            return await Task.Run(() => _reencode(bytes, format), ct);
        }
        catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException or DllNotFoundException or TypeInitializationException))
        {
            // The decoder's exception is dropped on purpose: its text may describe the content.
            // A missing native library or exhausted memory is the server's fault, not the picture's, so it surfaces.
            return PictureResult.Rejected(PictureRejection.Corrupt);
        }
        finally
        {
            _decodes.Release();
            Array.Clear(bytes);
        }
    }

    /// <summary>The whole upload, or null when it is longer than allowed. The stream's own length is not trusted.</summary>
    private static async Task<byte[]?> ReadLimitedAsync(Stream upload, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[64 * 1024];
        int read;
        while ((read = await upload.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > PictureLimits.MaxFileBytes) return null;
        }

        return buffer.ToArray();
    }

    private static PictureRejection? CheckSize(int width, int height)
    {
        if (width <= 0 || height <= 0) return PictureRejection.Corrupt;
        if (width > PictureLimits.MaxSide || height > PictureLimits.MaxSide) return PictureRejection.TooWide;
        return (long)width * height > PictureLimits.MaxPixels ? PictureRejection.TooManyPixels : null;
    }

    private static (int Width, int Height)? PngSize(ReadOnlySpan<byte> png)
    {
        if (png.Length < 24 || !png[12..16].SequenceEqual("IHDR"u8)) return null;
        return (BinaryPrimitives.ReadInt32BigEndian(png[16..]), BinaryPrimitives.ReadInt32BigEndian(png[20..]));
    }

    /// <summary>Walks the segments to the first start-of-frame marker.</summary>
    private static (int Width, int Height)? JpegSize(ReadOnlySpan<byte> jpeg)
    {
        var at = 2;
        while (at + 4 <= jpeg.Length)
        {
            if (jpeg[at] != 0xFF) return null;
            var marker = jpeg[at + 1];
            if (marker == 0xFF) { at++; continue; } // fill byte
            if (marker is 0x01 or (>= 0xD0 and <= 0xD7)) { at += 2; continue; } // no length
            if (marker is 0xD9 or 0xDA) return null;
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                if (at + 9 > jpeg.Length) return null;
                return (BinaryPrimitives.ReadUInt16BigEndian(jpeg[(at + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(jpeg[(at + 5)..]));
            }

            at += 2 + BinaryPrimitives.ReadUInt16BigEndian(jpeg[(at + 2)..]);
        }

        return null;
    }

    private static PictureResult Reencode(byte[] bytes, SKEncodedImageFormat format)
    {
        var corrupt = PictureResult.Rejected(PictureRejection.Corrupt);

        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.EncodedFormat != format) return corrupt;

        var width = codec.Info.Width;
        var height = codec.Info.Height;
        // Again, in case the decoder reads the header differently.
        if (CheckSize(width, height) is { } refused) return PictureResult.Rejected(refused);

        // Decoding into sRGB converts from whatever colour profile the upload carries.
        using var srgb = SKColorSpace.CreateSrgb();
        var alpha = codec.Info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Unpremul;
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, alpha, srgb);
        var pixels = GC.AllocateArray<uint>(width * height, pinned: true);
        var upright = pixels;
        try
        {
            // Anything but full success, such as a cut-off file, is refused. The first frame only.
            if (codec.GetPixels(info, Marshal.UnsafeAddrOfPinnedArrayElement(pixels, 0)) != SKCodecResult.Success)
                return corrupt;

            var origin = codec.EncodedOrigin;
            if (origin != SKEncodedOrigin.TopLeft) upright = Orient(pixels, width, height, origin);
            if (origin >= SKEncodedOrigin.LeftTop) (width, height) = (height, width);

            // No colour space on the way out: the pixels are sRGB already and no profile is written.
            var output = new SKImageInfo(width, height, SKColorType.Rgba8888, alpha);
            using var pixmap = new SKPixmap(output, Marshal.UnsafeAddrOfPinnedArrayElement(upright, 0), output.RowBytes);
            using var encoded = pixmap.Encode(format, JpegQuality);
            if (encoded is null) return corrupt;

            var contentType = format == SKEncodedImageFormat.Png ? "image/png" : "image/jpeg";
            return PictureResult.Accepted(new ProcessedPicture(encoded.ToArray(), contentType, width, height));
        }
        finally
        {
            Array.Clear(pixels);
            Array.Clear(upright);
        }
    }

    /// <summary>Applies the EXIF orientation by moving pixels, so nothing is resampled.</summary>
    private static uint[] Orient(uint[] source, int width, int height, SKEncodedOrigin origin)
    {
        var turned = origin >= SKEncodedOrigin.LeftTop;
        var targetWidth = turned ? height : width;
        var target = GC.AllocateArray<uint>(source.Length, pinned: true);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (toX, toY) = origin switch
                {
                    SKEncodedOrigin.TopRight => (width - 1 - x, y),
                    SKEncodedOrigin.BottomRight => (width - 1 - x, height - 1 - y),
                    SKEncodedOrigin.BottomLeft => (x, height - 1 - y),
                    SKEncodedOrigin.LeftTop => (y, x),
                    SKEncodedOrigin.RightTop => (height - 1 - y, x),
                    SKEncodedOrigin.RightBottom => (height - 1 - y, width - 1 - x),
                    SKEncodedOrigin.LeftBottom => (y, width - 1 - x),
                    _ => (x, y),
                };
                target[toY * targetWidth + toX] = source[y * width + x];
            }
        }

        return target;
    }
}
