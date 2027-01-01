using System.Globalization;

namespace AIBookstore.Web.Models;

/// <summary>Story text as a reader sees it; drawn by the _StoryText partial only.</summary>
public sealed record StoryText(string Text, string AgeGroup, string TestId)
{
    /// <summary>The paragraphs (from 0) shown in English within a translated story.</summary>
    public IReadOnlyList<int> Original { get; init; } = [];

    /// <summary>The one mapping from age group to story font size: younger readers, bigger letters.</summary>
    public string FontSize => string.Create(CultureInfo.InvariantCulture, $"{Rem(AgeGroup)}rem");

    private static decimal Rem(string ageGroup) => ageGroup switch
    {
        "preschool" => 1.75m,
        "class1-4" => 1.45m,
        "age11-14" => 1.2m,
        "age15-18" => 1.1m,
        _ => throw new ArgumentException("Unknown age group.", nameof(ageGroup))
    };
}
