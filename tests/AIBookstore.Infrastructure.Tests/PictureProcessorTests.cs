using System.Buffers.Binary;
using System.Text;
using AIBookstore.Application.Pictures;
using AIBookstore.Infrastructure.Pictures;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace AIBookstore.Infrastructure.Tests;

// Issue #56, slice T3, tests 8 to 12
public class PictureProcessorTests
{
    private readonly RecordingLogger _logger = new();

    private Task<PictureResult> Process(byte[] upload) =>
        new SkiaPictureProcessor(_logger).ProcessAsync(new MemoryStream(upload), CancellationToken.None);

    private async Task<ProcessedPicture> Accepted(byte[] upload)
    {
        var result = await Process(upload);
        Assert.Null(result.Rejection);
        return Assert.IsType<ProcessedPicture>(result.Picture);
    }

    private async Task Rejected(byte[] upload, PictureRejection reason)
    {
        var result = await Process(upload);
        Assert.Null(result.Picture);
        Assert.Equal(reason, result.Rejection);
    }

    // Test 8: the type comes from the content.

    [Fact]
    public async Task Jpeg_stays_jpeg_and_png_stays_png()
    {
        var jpeg = await Accepted(SyntheticPictures.Jpeg());
        var png = await Accepted(SyntheticPictures.Png());

        Assert.Equal(("image/jpeg", 64, 32), (jpeg.ContentType, jpeg.Width, jpeg.Height));
        Assert.Equal(new byte[] { 0xFF, 0xD8, 0xFF }, jpeg.Bytes[..3]);
        Assert.Equal(("image/png", 64, 32), (png.ContentType, png.Width, png.Height));
        Assert.Equal(SyntheticPictures.Png()[..8], png.Bytes[..8]);
    }

    [Theory]
    [InlineData("just a text file renamed to picture.jpg")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>")]
    [InlineData("GIF89a\u0001\0\u0001\0\0\0\0;")]
    [InlineData("%PDF-1.7")]
    [InlineData("RIFF\0\0\0\0WEBPVP8 ")]
    [InlineData("\0\0\0\u0018ftypheic")]
    public async Task Other_content_is_refused(string content) =>
        await Rejected(Encoding.UTF8.GetBytes(content), PictureRejection.UnsupportedType);

    [Fact]
    public async Task An_empty_upload_is_refused() => await Rejected([], PictureRejection.Empty);

    // Test 9: limits, checked before anything is decoded.

    [Fact]
    public async Task More_than_10_MB_is_refused_without_trusting_the_stream_length()
    {
        var stream = new EndlessStream(SyntheticPictures.Jpeg());

        var result = await new SkiaPictureProcessor(_logger).ProcessAsync(stream, CancellationToken.None);

        Assert.Equal(PictureRejection.TooLarge, result.Rejection);
        Assert.InRange(stream.BytesRead, PictureLimits.MaxFileBytes + 1, PictureLimits.MaxFileBytes + 128 * 1024);
    }

    [Fact]
    public async Task Exactly_10_MB_is_accepted()
    {
        var jpeg = SyntheticPictures.Jpeg();
        var padded = new byte[PictureLimits.MaxFileBytes];
        jpeg.CopyTo(padded, 0);

        await Accepted(padded);
    }

    [Theory]
    [InlineData(8001, 10, PictureRejection.TooWide)]
    [InlineData(10, 8001, PictureRejection.TooWide)]
    [InlineData(8000, 5001, PictureRejection.TooManyPixels)]
    [InlineData(60000, 60000, PictureRejection.TooWide)]
    public async Task A_bomb_is_refused_from_the_header(int width, int height, PictureRejection reason)
    {
        // The pixel data is far too short, so a decode attempt would report Corrupt instead.
        await Rejected(SyntheticPictures.PngClaiming(width, height), reason);
        await Rejected(SyntheticPictures.JpegClaiming(width, height), reason);
    }

    [Fact]
    public async Task The_largest_allowed_side_is_accepted()
    {
        var picture = await Accepted(SyntheticPictures.Png(PictureLimits.MaxSide, 2));

        Assert.Equal(PictureLimits.MaxSide, picture.Width);
    }

    // Test 10: nothing but pixels survives.

    [Fact]
    public async Task Jpeg_metadata_and_appended_bytes_are_gone()
    {
        var upload = SyntheticPictures.WithSegments(
            SyntheticPictures.Jpeg(),
            SyntheticPictures.Exif(1),
            SyntheticPictures.Segment(0xE1, [.. "http://ns.adobe.com/xap/1.0/\0<x:xmpmeta>SECRET-XMP</x:xmpmeta>"u8]),
            SyntheticPictures.Segment(0xED, [.. "Photoshop 3.0\0SECRET-IPTC"u8]),
            SyntheticPictures.Segment(0xFE, [.. "SECRET-COMMENT"u8]));
        upload = [.. upload, .. "SECRET-TRAILER"u8];
        Assert.Contains("SECRET-THUMBNAIL", Encoding.Latin1.GetString(upload));

        var picture = await Accepted(upload);

        var text = Encoding.Latin1.GetString(picture.Bytes);
        Assert.DoesNotContain("SECRET", text);
        Assert.DoesNotContain("Exif", text);
        // JFIF header, tables, frame, scan and end: no other APPn or comment segment.
        Assert.All(JpegMarkers(picture.Bytes), m => Assert.Contains(m, new byte[] { 0xE0, 0xDB, 0xC0, 0xC4, 0xDD, 0xDA }));
        Assert.Equal(new byte[] { 0xFF, 0xD9 }, picture.Bytes[^2..]);
    }

    [Fact]
    public async Task Png_text_exif_colour_profile_and_appended_bytes_are_gone()
    {
        var exif = SyntheticPictures.Exif(1)[10..];
        var upload = SyntheticPictures.WithChunks(
            SyntheticPictures.Png(),
            SyntheticPictures.PngChunk("tEXt", [.. "Comment\0SECRET-COMMENT"u8]),
            SyntheticPictures.PngChunk("iTXt", [.. "XML:com.adobe.xmp\0\0\0\0\0SECRET-XMP"u8]),
            SyntheticPictures.PngChunk("eXIf", exif),
            SyntheticPictures.PngChunk("prVt", [.. "SECRET-PRIVATE"u8]));
        upload = [.. upload, .. "SECRET-TRAILER"u8];

        var picture = await Accepted(upload);

        Assert.DoesNotContain("SECRET", Encoding.Latin1.GetString(picture.Bytes));
        Assert.All(PngChunks(picture.Bytes), c => Assert.Contains(c, new[] { "IHDR", "sBIT", "IDAT", "IEND" }));
        Assert.Equal(SyntheticPictures.PngChunk("IEND", []), picture.Bytes[^12..]);
    }

    [Fact]
    public async Task Png_keeps_its_transparency()
    {
        using var source = new SKBitmap(new SKImageInfo(4, 4, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        source.Erase(new SKColor(200, 100, 50, 128));

        var picture = await Accepted(SyntheticPictures.Encode(source, SKEncodedImageFormat.Png));

        using var decoded = SKBitmap.Decode(picture.Bytes);
        Assert.InRange(decoded.GetPixel(1, 1).Alpha, 127, 129);
        Assert.InRange(decoded.GetPixel(1, 1).Red, 198, 202);
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Png)]
    public async Task A_wide_gamut_picture_is_converted_to_srgb(SKEncodedImageFormat format)
    {
        using var p3 = SKColorSpace.CreateRgb(SKColorSpaceTransferFn.Srgb, SKColorSpaceXyz.DisplayP3);
        using var source = new SKBitmap(new SKImageInfo(16, 16, SKColorType.Rgba8888, SKAlphaType.Opaque, p3));
        source.Erase(new SKColor(200, 100, 100));
        var upload = SyntheticPictures.Encode(source, format);
        using var data = SKData.CreateCopy(upload);
        using var codec = SKCodec.Create(data);
        Assert.False(codec.Info.ColorSpace!.IsSrgb, "The fixture must carry a wide gamut profile.");
        using var stored = SKBitmap.Decode(codec, new SKImageInfo(16, 16, SKColorType.Rgba8888, SKAlphaType.Opaque, codec.Info.ColorSpace));

        var picture = await Accepted(upload);

        using var result = SKBitmap.Decode(picture.Bytes);
        // The same colour needs other numbers in sRGB than in P3: more red, less green.
        Assert.True(result.GetPixel(8, 8).Red >= stored.GetPixel(8, 8).Red + 8);
        Assert.True(result.GetPixel(8, 8).Green <= stored.GetPixel(8, 8).Green - 2);
    }

    // Test 11: all eight EXIF orientations come out upright.

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public async Task Every_orientation_comes_out_upright(ushort orientation)
    {
        // What the camera would store for the upright 64 x 32 picture under this orientation.
        using var upright = SyntheticPictures.Quarters();
        var turned = orientation >= 5;
        using var stored = new SKBitmap(new SKImageInfo(turned ? 32 : 64, turned ? 64 : 32, SKColorType.Rgba8888, SKAlphaType.Opaque));
        for (var y = 0; y < stored.Height; y++)
        {
            for (var x = 0; x < stored.Width; x++)
            {
                var (ux, uy) = orientation switch
                {
                    1 => (x, y),
                    2 => (63 - x, y),
                    3 => (63 - x, 31 - y),
                    4 => (x, 31 - y),
                    5 => (y, x),
                    6 => (63 - y, x),
                    7 => (63 - y, 31 - x),
                    _ => (y, 31 - x),
                };
                stored.SetPixel(x, y, upright.GetPixel(ux, uy));
            }
        }

        var upload = SyntheticPictures.WithSegments(
            SyntheticPictures.Encode(stored, SKEncodedImageFormat.Jpeg), SyntheticPictures.Exif(orientation));

        var picture = await Accepted(upload);

        Assert.Equal((64, 32), (picture.Width, picture.Height));
        using var result = SKBitmap.Decode(picture.Bytes);
        AssertNear(SyntheticPictures.TopLeft, result.GetPixel(8, 8));
        AssertNear(SyntheticPictures.TopRight, result.GetPixel(56, 8));
        AssertNear(SyntheticPictures.BottomLeft, result.GetPixel(8, 24));
        AssertNear(SyntheticPictures.BottomRight, result.GetPixel(56, 24));
    }

    // Test 12: corrupt input gives a code, never an exception.

    public static TheoryData<byte[]> CorruptInputs => new()
    {
        new byte[] { 0xFF, 0xD8, 0xFF },
        new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0xFF, 0xFF, 1, 2, 3 },
        SyntheticPictures.Jpeg(400, 300)[..^400],
        SyntheticPictures.Png(400, 300)[..120],
        SyntheticPictures.Png()[..8],
        SyntheticPictures.PngClaiming(0, 10),
        SyntheticPictures.PngClaiming(100, 100),
    };

    [Theory]
    [MemberData(nameof(CorruptInputs))]
    public async Task Corrupt_input_is_refused_with_a_code(byte[] upload) =>
        await Rejected(upload, PictureRejection.Corrupt);

    // Audit L3: a server out of memory is not the customer's picture being broken.
    [Fact]
    public async Task Running_out_of_memory_surfaces_instead_of_calling_the_picture_corrupt()
    {
        var processor = new SkiaPictureProcessor(_logger, (_, _) => throw new OutOfMemoryException());

        await Assert.ThrowsAsync<OutOfMemoryException>(() =>
            processor.ProcessAsync(new MemoryStream(SyntheticPictures.Jpeg()), CancellationToken.None));

        Assert.Empty(_logger.Messages);
    }

    [Fact]
    public async Task Any_other_decoder_failure_is_still_a_corrupt_picture()
    {
        var processor = new SkiaPictureProcessor(_logger, (_, _) => throw new InvalidOperationException("SECRET-CONTENT"));

        var result = await processor.ProcessAsync(new MemoryStream(SyntheticPictures.Jpeg()), CancellationToken.None);

        Assert.Equal(PictureRejection.Corrupt, result.Rejection);
        Assert.Equal("PictureRejected Corrupt", Assert.Single(_logger.Messages));
    }

    // Regression: every scan is another pass over the whole picture, so a small file could keep a decoder busy.
    // The refusal comes from the decoder's own scan limit; this notices if an upgrade drops it.
    [Fact]
    public async Task A_jpeg_with_very_many_scans_is_refused()
    {
        var few = await Accepted(SyntheticPictures.ProgressiveJpeg(64));
        Assert.Equal((8, 8), (few.Width, few.Height));

        await Rejected(SyntheticPictures.ProgressiveJpeg(500), PictureRejection.Corrupt);
    }

    [Fact]
    public async Task A_rejection_logs_only_its_code()
    {
        await Process(Encoding.UTF8.GetBytes("SECRET-CONTENT"));

        Assert.Equal("PictureRejected UnsupportedType", Assert.Single(_logger.Messages));
    }

    [Fact]
    public async Task An_accepted_picture_logs_nothing()
    {
        await Accepted(SyntheticPictures.Jpeg());

        Assert.Empty(_logger.Messages);
    }

    [Fact]
    public async Task Cancellation_is_not_turned_into_a_rejection()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new SkiaPictureProcessor(_logger).ProcessAsync(new MemoryStream(SyntheticPictures.Jpeg()), cts.Token));
    }

    private static void AssertNear(SKColor expected, SKColor actual)
    {
        Assert.InRange(actual.Red, expected.Red - 40, expected.Red + 40);
        Assert.InRange(actual.Green, expected.Green - 40, expected.Green + 40);
        Assert.InRange(actual.Blue, expected.Blue - 40, expected.Blue + 40);
    }

    /// <summary>Markers of all segments up to and including the first scan.</summary>
    private static List<byte> JpegMarkers(byte[] jpeg)
    {
        var markers = new List<byte>();
        for (var at = 2; at + 4 <= jpeg.Length; at += 2 + BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(at + 2)))
        {
            markers.Add(jpeg[at + 1]);
            if (jpeg[at + 1] == 0xDA) break;
        }

        return markers;
    }

    private static List<string> PngChunks(byte[] png)
    {
        var chunks = new List<string>();
        for (var at = 8; at + 12 <= png.Length; at += 12 + (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at)))
        {
            chunks.Add(Encoding.ASCII.GetString(png, at + 4, 4));
        }

        return chunks;
    }

    /// <summary>Starts with the given bytes, then zeros for ever; has no length.</summary>
    private sealed class EndlessStream(byte[] start) : Stream
    {
        public int BytesRead { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            for (var i = 0; i < count; i++)
            {
                buffer[offset + i] = BytesRead < start.Length ? start[BytesRead] : (byte)0;
                BytesRead++;
            }

            return count;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class RecordingLogger : ILogger<SkiaPictureProcessor>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Assert.Null(exception);
            Messages.Add(formatter(state, exception));
        }
    }
}
