namespace AIBookstore.Application.Pictures;

/// <summary>Upload limits of order-design.md section 3.3.</summary>
public static class PictureLimits
{
    public const int MaxFileBytes = 10 * 1024 * 1024;
    public const int MaxSide = 8000;
    public const long MaxPixels = 40_000_000;
    public const int MaxPicturesPerOrder = 4;
    public const long MaxBytesPerOrder = 40L * 1024 * 1024;
    public const int MaxConcurrentDecodes = 2;
}

/// <summary>Closed reason codes. Only these may be logged or shown; never a name, size or content.</summary>
public enum PictureRejection
{
    Empty,
    TooLarge,
    UnsupportedType,
    TooWide,
    TooManyPixels,
    Corrupt,
}

/// <summary>A new image built from pixels only: no metadata of the upload survives.</summary>
public sealed record ProcessedPicture(byte[] Bytes, string ContentType, int Width, int Height);

/// <summary>Exactly one of the two is set.</summary>
public sealed record PictureResult(ProcessedPicture? Picture, PictureRejection? Rejection)
{
    public static PictureResult Accepted(ProcessedPicture picture) => new(picture, null);

    public static PictureResult Rejected(PictureRejection reason) => new(null, reason);
}

public interface IPictureProcessor
{
    /// <summary>Checks and re-encodes one upload in memory. The file name and declared type are never needed.</summary>
    Task<PictureResult> ProcessAsync(Stream upload, CancellationToken ct);
}
