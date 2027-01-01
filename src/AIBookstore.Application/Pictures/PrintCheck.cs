namespace AIBookstore.Application.Pictures;

public enum PrintQuality
{
    Fine,
    MayLookSoft,
    TooLow,
}

public sealed record PrintCheckResult(double EffectiveDpi, PrintQuality Quality)
{
    /// <summary>A strong warning: ordering needs a tick. A picture is never refused for it.</summary>
    public bool NeedsConfirmation => Quality == PrintQuality.TooLow;
}

public static class PrintCheck
{
    /// <summary>Assumed page size until the trim size is decided.</summary>
    public const double PageSideMm = 210;

    private const double MmPerInch = 25.4;
    private const double FineDpi = 250;
    private const double LowDpi = 150;

    /// <summary>The picture fills the slot and is cropped, so the side with fewer pixels per mm decides.</summary>
    public static PrintCheckResult For(int width, int height, double slotWidthMm, double slotHeightMm)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (!(slotWidthMm > 0)) throw new ArgumentOutOfRangeException(nameof(slotWidthMm));
        if (!(slotHeightMm > 0)) throw new ArgumentOutOfRangeException(nameof(slotHeightMm));

        var dpi = Math.Min(width * MmPerInch / slotWidthMm, height * MmPerInch / slotHeightMm);
        // A hair of rounding error must not push a picture of exactly 150 or 250 DPI down a band.
        var rounded = Math.Round(dpi, 6);
        var quality = rounded >= FineDpi ? PrintQuality.Fine
            : rounded >= LowDpi ? PrintQuality.MayLookSoft
            : PrintQuality.TooLow;
        return new PrintCheckResult(dpi, quality);
    }
}
