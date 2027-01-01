using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace AIBookstore.Application.Stories;

// Personal data: a class, not a string, so it cannot be printed or serialised by accident.
public sealed class ChildName
{
    private const int MaxLength = 30;

    private readonly string _value;

    private ChildName(string value)
    {
        _value = value;
    }

    public static bool TryCreate(string? input, [NotNullWhen(true)] out ChildName? name)
    {
        name = null;
        if (input is null)
        {
            return false;
        }

        string value;
        try
        {
            value = input.Normalize(NormalizationForm.FormC).Trim();
        }
        catch (ArgumentException)
        {
            // Invalid Unicode, such as a lone surrogate.
            return false;
        }

        if (!IsValid(value))
        {
            return false;
        }

        name = new ChildName(value);
        return true;
    }

    public string Reveal() => _value;

    public override string ToString() => "***";

    private static bool IsValid(string value)
    {
        var length = 0;
        var hasLetter = false;
        var markAllowed = false;

        foreach (var rune in value.EnumerateRunes())
        {
            if (++length > MaxLength)
            {
                return false;
            }

            if (Rune.IsLetter(rune))
            {
                hasLetter = true;
                markAllowed = true;
            }
            else if (IsCombiningMark(rune))
            {
                // A mark belongs to the letter before it, possibly after other marks.
                if (!markAllowed)
                {
                    return false;
                }
            }
            else if (rune.Value is ' ' or '-' or '\'' or '\u2019')
            {
                markAllowed = false;
            }
            else
            {
                return false;
            }
        }

        return hasLetter;
    }

    private static bool IsCombiningMark(Rune rune) => Rune.GetUnicodeCategory(rune) is
        UnicodeCategory.NonSpacingMark or
        UnicodeCategory.SpacingCombiningMark or
        UnicodeCategory.EnclosingMark;
}
