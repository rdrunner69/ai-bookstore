using System.Buffers.Binary;
using System.Text;
using SkiaSharp;

namespace AIBookstore.Infrastructure.Tests;

/// <summary>Test pictures drawn in code: flat colour blocks, never a photo of anyone.</summary>
internal static class SyntheticPictures
{
    public static readonly SKColor TopLeft = new(220, 30, 30);
    public static readonly SKColor TopRight = new(30, 200, 30);
    public static readonly SKColor BottomLeft = new(30, 30, 220);
    public static readonly SKColor BottomRight = new(230, 230, 40);

    /// <summary>Four coloured quarters, so that every turn and mirror is recognisable.</summary>
    public static SKBitmap Quarters(int width = 64, int height = 32)
    {
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var left = x < width / 2;
                bitmap.SetPixel(x, y, y < height / 2 ? (left ? TopLeft : TopRight) : (left ? BottomLeft : BottomRight));
            }
        }

        return bitmap;
    }

    public static byte[] Encode(SKBitmap bitmap, SKEncodedImageFormat format)
    {
        using var data = bitmap.Encode(format, 95);
        return data.ToArray();
    }

    public static byte[] Jpeg(int width = 64, int height = 32)
    {
        using var bitmap = Quarters(width, height);
        return Encode(bitmap, SKEncodedImageFormat.Jpeg);
    }

    public static byte[] Png(int width = 64, int height = 32)
    {
        using var bitmap = Quarters(width, height);
        return Encode(bitmap, SKEncodedImageFormat.Png);
    }

    /// <summary>
    /// A valid 8x8 grey progressive JPEG with the given number of scans, at most 883: one DC scan, then
    /// each of the 63 AC coefficients by successive approximation. Every scan is a single all-zero code.
    /// </summary>
    public static byte[] ProgressiveJpeg(int scans)
    {
        const int top = 13;
        byte[] table = [1, .. new byte[15], 0]; // one code, one bit long, for the symbol 0

        static byte[] Scan(int from, int to, int approximation) =>
            [.. Segment(0xDA, [1, 1, 0, (byte)from, (byte)to, (byte)approximation]), 0x7F];

        var ac = from low in Enumerable.Range(0, top + 1).Reverse()
                 from k in Enumerable.Range(1, 63)
                 select Scan(k, k, ((low == top ? 0 : low + 1) << 4) | low);

        return
        [
            0xFF, 0xD8,
            .. Segment(0xDB, [0, .. Enumerable.Repeat((byte)1, 64)]),
            .. Segment(0xC2, [8, 0, 8, 0, 8, 1, 1, 0x11, 0]),
            .. Segment(0xC4, [0x00, .. table]),
            .. Segment(0xC4, [0x10, .. table]),
            .. Scan(0, 0, 0),
            .. ac.Take(scans - 1).SelectMany(s => s),
            0xFF, 0xD9,
        ];
    }

    /// <summary>A JPEG segment: marker, length, payload.</summary>
    public static byte[] Segment(byte marker, byte[] payload)
    {
        var segment = new byte[payload.Length + 4];
        segment[0] = 0xFF;
        segment[1] = marker;
        BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(2), (ushort)(payload.Length + 2));
        payload.CopyTo(segment, 4);
        return segment;
    }

    /// <summary>Puts segments right after the start-of-image marker.</summary>
    public static byte[] WithSegments(byte[] jpeg, params byte[][] segments) =>
        [.. jpeg[..2], .. segments.SelectMany(s => s), .. jpeg[2..]];

    /// <summary>
    /// An EXIF APP1 block with an orientation, a camera text, a GPS position and an embedded thumbnail,
    /// all holding recognisable marker texts.
    /// </summary>
    public static byte[] Exif(ushort orientation)
    {
        var tiff = new MemoryStream();
        var writer = new BinaryWriter(tiff); // little endian, as "II" declares

        void Entry(ushort tag, ushort type, uint count, uint value)
        {
            writer.Write(tag);
            writer.Write(type);
            writer.Write(count);
            writer.Write(value);
        }

        var make = Encoding.ASCII.GetBytes("SECRET-CAMERA\0");
        var thumbnail = Jpeg(8, 8).Concat(Encoding.ASCII.GetBytes("SECRET-THUMBNAIL")).ToArray();
        const uint ifd0 = 8;
        const uint ifd0Length = 2 + 3 * 12 + 4;
        var makeAt = ifd0 + ifd0Length;
        var gpsAt = makeAt + (uint)make.Length;
        const uint gpsLength = 2 + 2 * 12 + 4;
        var latitudeAt = gpsAt + gpsLength;
        var ifd1 = latitudeAt + 24;
        const uint ifd1Length = 2 + 2 * 12 + 4;
        var thumbnailAt = ifd1 + ifd1Length;

        writer.Write("II"u8);
        writer.Write((ushort)42);
        writer.Write(ifd0);

        writer.Write((ushort)3);
        Entry(0x010F, 2, (uint)make.Length, makeAt); // Make
        Entry(0x0112, 3, 1, orientation);
        Entry(0x8825, 4, 1, gpsAt); // GPS IFD
        writer.Write(ifd1);
        writer.Write(make);

        writer.Write((ushort)2);
        Entry(0x0001, 2, 2, 'N'); // GPSLatitudeRef
        Entry(0x0002, 5, 3, latitudeAt); // GPSLatitude
        writer.Write(0u);
        foreach (var part in new uint[] { 52, 1, 31, 1, 12, 1 }) writer.Write(part);

        writer.Write((ushort)2);
        Entry(0x0201, 4, 1, thumbnailAt);
        Entry(0x0202, 4, 1, (uint)thumbnail.Length);
        writer.Write(0u);
        writer.Write(thumbnail);
        writer.Flush();

        return Segment(0xE1, [.. "Exif\0\0"u8, .. tiff.ToArray()]);
    }

    public static byte[] PngChunk(string type, byte[] data)
    {
        var chunk = new byte[data.Length + 12];
        BinaryPrimitives.WriteUInt32BigEndian(chunk, (uint)data.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(chunk, 4);
        data.CopyTo(chunk, 8);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(data.Length + 8), Crc(chunk.AsSpan(4, data.Length + 4)));
        return chunk;
    }

    /// <summary>Puts chunks right after IHDR (8 bytes signature + 25 bytes IHDR).</summary>
    public static byte[] WithChunks(byte[] png, params byte[][] chunks) =>
        [.. png[..33], .. chunks.SelectMany(c => c), .. png[33..]];

    /// <summary>A tiny PNG whose header claims a huge picture.</summary>
    public static byte[] PngClaiming(int width, int height)
    {
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = 2;
        return [.. Png()[..8], .. PngChunk("IHDR", header), .. PngChunk("IDAT", [0x78, 0x9C, 3, 0, 0, 0, 0, 1]), .. PngChunk("IEND", [])];
    }

    /// <summary>A real JPEG whose frame header is rewritten to claim another size.</summary>
    public static byte[] JpegClaiming(int width, int height)
    {
        var jpeg = Jpeg();
        var at = 2;
        while (jpeg[at + 1] is not (0xC0 or 0xC1 or 0xC2))
        {
            at += 2 + BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(at + 2));
        }

        BinaryPrimitives.WriteUInt16BigEndian(jpeg.AsSpan(at + 5), (ushort)height);
        BinaryPrimitives.WriteUInt16BigEndian(jpeg.AsSpan(at + 7), (ushort)width);
        return jpeg;
    }

    private static uint Crc(ReadOnlySpan<byte> bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in bytes)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++) crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
        }

        return ~crc;
    }
}
