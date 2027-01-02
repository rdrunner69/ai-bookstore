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
        For(language, dedicationKey, translation, string.Empty, isPublicDomain: false);

    public BookTexts For(string language, string dedicationKey, StoryTranslation translation,
        string source, bool isPublicDomain)
    {
        if (dedicationKey.Length > 0 && !BookOptions.Dedications.Contains(dedicationKey))
        {
            throw new ArgumentException("Unknown dedication.", nameof(dedicationKey));
        }

        var culture = CultureInfo.GetCultureInfo(language);
        var imprint = new List<string> { Text("ImprintRights", culture), SourceLine(source, isPublicDomain, culture) };
        if (translation == StoryTranslation.Machine)
        {
            imprint.Add(Text("ImprintMachineTranslation", culture));
        }

        return new BookTexts(
            dedicationKey.Length == 0 ? null : Text("Dedication_" + dedicationKey, culture),
            imprint);
    }

    // Without a credit, only a story that is not public-domain is the shop's own.
    private static string SourceLine(string source, bool isPublicDomain, CultureInfo culture)
    {
        if (string.IsNullOrWhiteSpace(source) && isPublicDomain)
        {
            return Text("ImprintSourceUnknown", culture);
        }

        return string.Format(
            culture, Text("ImprintSource", culture), string.IsNullOrWhiteSpace(source) ? OwnSource : source);
    }

    private static string Text(string key, CultureInfo culture) =>
        Resources.GetString(key, culture)
        ?? throw new InvalidOperationException($"Book text '{key}' is missing.");
}
