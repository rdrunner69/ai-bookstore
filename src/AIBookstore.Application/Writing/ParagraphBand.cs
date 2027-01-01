namespace AIBookstore.Application.Writing;

// Words per paragraph by age group and language (story-structure.md section 2).
internal static class ParagraphBand
{
    public static (int Min, int Max) For(string ageGroup, string language) => (ageGroup, language) switch
    {
        ("preschool", "en") => (10, 35),
        ("preschool", "de") => (10, 30),
        ("class1-4", "en") => (20, 60),
        ("class1-4", "de") => (20, 50),
        ("age11-14", "en") => (40, 120),
        ("age11-14", "de") => (35, 100),
        ("age15-18", "en") => (60, 150),
        ("age15-18", "de") => (50, 130),
        _ => throw new ArgumentException("Unknown age group or language.")
    };
}
