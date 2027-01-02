using System.Globalization;
using System.Resources;
using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;

namespace AIBookstore.Infrastructure.Books;

/// <summary>
/// Reads the printed sentences from <c>Resources/Book.resx</c> (German) and <c>Book.en.resx</c>.
/// The culture is always the book language, never that of the current request.
/// </summary>
public sealed class ResxBookTextSource : IBookTextSource
{
    private static readonly ResourceManager Resources =
        new("AIBookstore.Infrastructure.Resources.Book", typeof(ResxBookTextSource).Assembly);

    private const string OwnSource = "AI Bookstore";

    public BookTexts For(string language, string dedicationKey, StoryTranslation translation) =>
        For(language, dedicationKey, translation, string.Empty);

    public BookTexts For(string language, string dedicationKey, StoryTranslation translation, string source)
    {
        if (dedicationKey.Length > 0 && !BookOptions.Dedications.Contains(dedicationKey))
        {
            throw new ArgumentException("Unknown dedication.", nameof(dedicationKey));
        }

        var culture = CultureInfo.GetCultureInfo(language);
        var imprint = new List<string> { Text("ImprintRights", culture), SourceLine(source, culture) };
        if (translation == StoryTranslation.Machine)
        {
            imprint.Add(Text("ImprintMachineTranslation", culture));
        }

        return new BookTexts(
            dedicationKey.Length == 0 ? null : Text("Dedication_" + dedicationKey, culture),
            imprint);
    }

    private static string SourceLine(string source, CultureInfo culture) =>
        string.Format(culture, Text("ImprintSource", culture), string.IsNullOrWhiteSpace(source) ? OwnSource : source);

    private static string Text(string key, CultureInfo culture) =>
        Resources.GetString(key, culture)
        ?? throw new InvalidOperationException($"Book text '{key}' is missing.");
}
