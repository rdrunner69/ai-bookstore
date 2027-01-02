using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Xml.Linq;
using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;
using Microsoft.Extensions.DependencyInjection;

namespace AIBookstore.Infrastructure.Tests;

/// <summary>
/// #68 book-preview design slice S2: the sentences printed in a book, in the book language.
/// The seam does not exist yet, so it is reached by reflection and a missing part fails an assertion.
/// </summary>
public class BookTextSourceTests
{
    private const string MachineNoticeDe = "Maschinell übersetzt, noch nicht geprüft.";
    private const string MachineNoticeEn = "Machine translated, not yet reviewed.";

    // The shopper picks these sentences on the product page; the book must print the same ones.
    private static readonly Dictionary<string, string> German = new()
    {
        ["love"] = "Für dich, mit ganz viel Liebe.",
        ["adventure"] = "Auf viele gemeinsame Abenteuer!",
        ["dream"] = "Träum groß und lies weiter."
    };

    private static readonly Dictionary<string, string> English = new()
    {
        ["love"] = "For you, with lots of love.",
        ["adventure"] = "Here is to many adventures together!",
        ["dream"] = "Dream big and keep reading."
    };

    // T11
    [Theory]
    [InlineData("de", "en", "love")]
    [InlineData("de", "en", "adventure")]
    [InlineData("de", "en", "dream")]
    [InlineData("en", "de", "love")]
    [InlineData("en", "de", "adventure")]
    [InlineData("en", "de", "dream")]
    public void For_BookLanguageDiffersFromUiLanguage_ReturnsBookLanguageTexts(
        string bookLanguage, string uiLanguage, string key)
    {
        var expected = bookLanguage == "de" ? German[key] : English[key];

        var underOtherUi = Texts(uiLanguage, bookLanguage, key, StoryTranslation.Original);
        var underSameUi = Texts(bookLanguage, bookLanguage, key, StoryTranslation.Original);

        Assert.Equal(expected, underOtherUi.Dedication);
        Assert.NotEmpty(underOtherUi.Imprint);
        Assert.Equal(underSameUi.Imprint, underOtherUi.Imprint);
    }

    // T11: the imprint itself is translated, not only the dedication.
    [Fact]
    public void For_GermanAndEnglishBook_ImprintsDiffer()
    {
        var german = Texts("en", "de", "love", StoryTranslation.Original);
        var english = Texts("en", "en", "love", StoryTranslation.Original);

        Assert.NotEqual(german.Imprint, english.Imprint);
        Assert.All(german.Imprint.Concat(english.Imprint), line => Assert.False(string.IsNullOrWhiteSpace(line)));
    }

    // T12
    [Theory]
    [InlineData("nope")]
    [InlineData("Love ")]
    [InlineData("Dedication_love")]
    public void For_UnknownDedicationKey_IsRefused(string key)
    {
        var source = Source();

        Assert.ThrowsAny<ArgumentException>(() => For(source, "de", key, StoryTranslation.Original));
    }

    // T12: "no dedication" is a choice on the product page, not an unknown key.
    [Fact]
    public void For_EmptyDedicationKey_ReturnsImprintWithoutDedication()
    {
        var texts = Texts("de", "de", string.Empty, StoryTranslation.Original);

        Assert.Null(texts.Dedication);
        Assert.NotEmpty(texts.Imprint);
    }

    // T13
    [Theory]
    [InlineData("de", MachineNoticeDe)]
    [InlineData("en", MachineNoticeEn)]
    public void For_MachineTranslation_ImprintContainsTheNotice(string language, string notice)
    {
        var texts = Texts("en", language, "love", StoryTranslation.Machine);

        Assert.Single(texts.Imprint, line => line == notice);
    }

    // T13: only an unreviewed translation carries the notice.
    [Theory]
    [InlineData("de", StoryTranslation.Original, MachineNoticeDe)]
    [InlineData("de", StoryTranslation.Reviewed, MachineNoticeDe)]
    [InlineData("en", StoryTranslation.Original, MachineNoticeEn)]
    [InlineData("en", StoryTranslation.Reviewed, MachineNoticeEn)]
    public void For_OriginalOrReviewedText_ImprintHasNoMachineNotice(
        string language, StoryTranslation translation, string notice)
    {
        var texts = Texts("en", language, "love", translation);

        Assert.NotEmpty(texts.Imprint);
        Assert.DoesNotContain(notice, texts.Imprint);
    }

    // T14
    [Fact]
    public void Resx_BookTexts_GermanAndEnglishHaveTheSameKeys()
    {
        var german = Resx("Book.resx");
        var english = Resx("Book.en.resx");

        Assert.Equal(german.Keys.Order(), english.Keys.Order());
        Assert.All(German.Values, sentence => Assert.Contains(sentence, german.Values));
        Assert.All(English.Values, sentence => Assert.Contains(sentence, english.Values));
        Assert.Contains(MachineNoticeDe, german.Values);
        Assert.Contains(MachineNoticeEn, english.Values);
        Assert.All(german.Values.Concat(english.Values), value => Assert.False(string.IsNullOrWhiteSpace(value)));
    }

    private static Dictionary<string, string> Resx(string file)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "AIBookstore.sln")))
        {
            folder = folder.Parent;
        }

        Assert.True(folder is not null, "AIBookstore.sln not found above the test output.");
        var path = Path.Combine(folder!.FullName, "src", "AIBookstore.Infrastructure", "Resources", file);
        Assert.True(File.Exists(path), $"Missing seam: src/AIBookstore.Infrastructure/Resources/{file}");

        return XDocument.Load(path).Root!.Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string)e.Element("value")!);
    }

    private static Type ApplicationType(string name)
    {
        var type = typeof(BookPlanner).Assembly.GetType("AIBookstore.Application.Books." + name);
        Assert.True(type is not null, $"Missing seam: AIBookstore.Application.Books.{name}");
        return type!;
    }

    // Whatever class in Infrastructure implements the interface, with the usual framework services.
    private static object Source()
    {
        var contract = ApplicationType("IBookTextSource");
        var implementations = typeof(DependencyInjection).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && contract.IsAssignableFrom(t))
            .ToList();
        Assert.True(implementations.Count == 1,
            $"Missing seam: one IBookTextSource in Infrastructure, found {implementations.Count}");

        var services = new ServiceCollection();
        services.AddLogging();
        return ActivatorUtilities.CreateInstance(services.BuildServiceProvider(), implementations[0]);
    }

    private static object For(object source, string language, string dedicationKey, StoryTranslation translation)
    {
        var method = ApplicationType("IBookTextSource")
            .GetMethod("For", [typeof(string), typeof(string), typeof(StoryTranslation)]);
        Assert.True(method is not null,
            "Missing seam: IBookTextSource.For(string language, string dedicationKey, StoryTranslation translation)");

        try
        {
            return method!.Invoke(source, [language, dedicationKey, translation])!;
        }
        catch (TargetInvocationException e) when (e.InnerException is not null)
        {
            ExceptionDispatchInfo.Throw(e.InnerException);
            throw;
        }
    }

    private static (string? Dedication, IReadOnlyList<string> Imprint) Texts(
        string uiLanguage, string bookLanguage, string dedicationKey, StoryTranslation translation)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(uiLanguage);
        try
        {
            var texts = For(Source(), bookLanguage, dedicationKey, translation);
            return ((string?)Property(texts, "Dedication"), (IReadOnlyList<string>)Property(texts, "Imprint")!);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    private static object? Property(object target, string name)
    {
        var property = target.GetType().GetProperty(name);
        Assert.True(property is not null, $"Missing seam: {target.GetType().Name}.{name}");
        return property!.GetValue(target);
    }
}
