using AIBookstore.Application.Pictures;

namespace AIBookstore.Application.Tests;

// Issue #56, slice T3, test 13
public class PrintCheckTests
{
    // A 254 mm slot is 10 inches, so pixels / 10 is the DPI.
    [Theory]
    [InlineData(1490, PrintQuality.TooLow)]
    [InlineData(1499, PrintQuality.TooLow)]
    [InlineData(1500, PrintQuality.MayLookSoft)]
    [InlineData(2490, PrintQuality.MayLookSoft)]
    [InlineData(2499, PrintQuality.MayLookSoft)]
    [InlineData(2500, PrintQuality.Fine)]
    public void Bands_are_at_150_and_250_dpi(int pixels, PrintQuality expected)
    {
        var result = PrintCheck.For(pixels, pixels, 254, 254);

        Assert.Equal(expected, result.Quality);
        Assert.Equal(pixels / 10.0, result.EffectiveDpi, 6);
    }

    [Theory]
    [InlineData(6000, 1490, PrintQuality.TooLow)]   // wide picture: the height limits
    [InlineData(1500, 6000, PrintQuality.MayLookSoft)] // tall picture: the width limits
    [InlineData(6000, 2500, PrintQuality.Fine)]
    public void Dpi_uses_the_picture_as_cropped_to_fill_the_slot(int width, int height, PrintQuality expected) =>
        Assert.Equal(expected, PrintCheck.For(width, height, 254, 254).Quality);

    [Fact]
    public void A_slot_that_is_not_square_crops_the_other_side()
    {
        // 254 x 127 mm is 10 x 5 inches; 3000 x 3000 fills it with 300 DPI across.
        Assert.Equal(300, PrintCheck.For(3000, 3000, 254, 127).EffectiveDpi, 6);
    }

    [Theory]
    [InlineData(1000, true)]
    [InlineData(1800, false)]
    public void Only_the_strong_warning_needs_a_tick(int pixels, bool expected) =>
        Assert.Equal(expected, PrintCheck.For(pixels, pixels, 254, 254).NeedsConfirmation);

    [Theory]
    [InlineData(0, 10, 210, 210)]
    [InlineData(10, -1, 210, 210)]
    [InlineData(10, 10, 0, 210)]
    [InlineData(10, 10, 210, double.NaN)]
    public void Nonsense_sizes_are_refused(int width, int height, double slotWidth, double slotHeight) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PrintCheck.For(width, height, slotWidth, slotHeight));
}
