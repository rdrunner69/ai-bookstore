using System.Globalization;

namespace AIBookstore.Application.Accounts;

public sealed record ChildInput(string Nickname, int BirthYear, string Wording);

public static class ChildProfileRules
{
    public const int MaxChildren = 6;
    public const int MaxNicknameLength = 30;
    public const int MaxAge = 18;

    public static IReadOnlyList<string> Wordings { get; } = ["neutral", "boy", "girl"];

    /// <summary>Returns the accepted values, or null and the code of the first error.</summary>
    public static ChildInput? Validate(
        string? nickname, string? birthYear, string? wording, int currentYear, out string? error)
    {
        var name = nickname?.Trim() ?? "";
        if (name.Length is 0 or > MaxNicknameLength || name.Any(c => char.IsControl(c) || c is '<' or '>'))
        {
            error = "Nickname";
            return null;
        }

        if (!int.TryParse(birthYear, NumberStyles.None, CultureInfo.InvariantCulture, out var year)
            || year > currentYear || year < currentYear - MaxAge)
        {
            error = "BirthYear";
            return null;
        }

        if (wording is null || !Wordings.Contains(wording))
        {
            error = "Wording";
            return null;
        }

        error = null;
        return new ChildInput(name, year, wording);
    }
}
