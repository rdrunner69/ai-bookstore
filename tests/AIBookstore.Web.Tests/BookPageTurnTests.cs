using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;

namespace AIBookstore.Web.Tests;

/// <summary>
/// #68 S4: page turn. There is no script runner, so these check the served markup, CSS and script;
/// behaviour in a browser is on the PR checklist.
/// Contract: buttons "book-previous" and "book-next", live region "book-status" with the label
/// templates data-one="... {0} ... {1}" (page, total) and data-two="... {0} ... {1} ... {2}"
/// (first, last, total). Controls are hidden until the script runs. The script adds "is-paged"
/// to ol.book and sets "hidden" on the sheets outside the current spread.
/// </summary>
public class BookPageTurnTests
{
    private sealed record Rule(string Selector, string Body);

    private static async Task<(StoreTestSite Site, WebTestHost Host, string Url)> Open()
    {
        var site = new StoreTestSite();
        var id = site.Add("preschool", "fox", "The Fox");
        var host = site.Open();
        await Task.CompletedTask;
        return (site, host, $"/stories/{id}/book");
    }

    private static async Task<string> Asset(WebTestHost host, string url) =>
        Regex.Replace(await host.Client.GetStringAsync(url), @"/\*.*?\*/|(?m:^\s*//[^\r\n]*)", "", RegexOptions.Singleline);

    // Splits CSS into its top-level blocks: plain rules and whole at-rules.
    private static IEnumerable<Rule> Blocks(string css)
    {
        int depth = 0, start = 0, open = 0;
        for (var i = 0; i < css.Length; i++)
        {
            if (css[i] == '{' && depth++ == 0) open = i;
            else if (css[i] == '}' && --depth == 0)
            {
                yield return new Rule(css[start..open].Trim(), css[(open + 1)..i]);
                start = i + 1;
            }
        }
    }

    // All rules outside at-rules, from style elements and stylesheets in document order.
    private static async Task<List<Rule>> PageRules(WebTestHost host, IHtmlDocument document)
    {
        var rules = new List<Rule>();
        foreach (var element in document.QuerySelectorAll("style, link[rel=stylesheet]"))
        {
            var css = element.LocalName == "style"
                ? Regex.Replace(element.TextContent, @"/\*.*?\*/", "", RegexOptions.Singleline)
                : await Asset(host, element.GetAttribute("href")!);
            rules.AddRange(Blocks(css).Where(r => !r.Selector.StartsWith('@')));
        }

        return rules;
    }

    private static int Specificity(string selector)
    {
        var ids = Regex.Matches(selector, @"#[\w-]+").Count;
        var classes = Regex.Matches(selector, @"\.[\w-]+|\[[^\]]*\]|:[\w-]+").Count;
        var bare = Regex.Replace(selector, @"[#.:][\w-]+|\[[^\]]*\]", "");
        return ids * 10000 + classes * 100 + Regex.Matches(bare, @"[a-zA-Z][\w-]*").Count;
    }

    // The value the cascade gives the element, or null when no rule sets the property.
    private static string? Effective(IEnumerable<Rule> rules, IElement element, string property)
    {
        string? value = null;
        var best = -1;
        foreach (var rule in rules)
        {
            var matching = rule.Selector.Split(',').Select(s => s.Trim())
                .Where(s => s.Length > 0 && !s.Contains("::") && element.Matches(s))
                .Select(Specificity).ToArray();
            if (matching.Length == 0) continue;
            foreach (var declaration in rule.Body.Split(';'))
            {
                var parts = declaration.Split(':', 2);
                if (parts.Length != 2) continue;
                var name = parts[0].Trim();
                if (name != property && !(property == "overflow-y" && name == "overflow")) continue;
                var weight = matching.Max() + (parts[1].Contains("!important") ? 1_000_000 : 0);
                if (weight < best) continue;
                best = weight;
                value = parts[1].Replace("!important", "").Trim();
            }
        }

        return value;
    }

    // T24
    [Fact]
    public async Task Book_Controls_HaveAccessibleNamesAndALiveRegion()
    {
        var (site, host, url) = await Open();
        using var _ = site;

        var german = await host.Page(url);
        host.Client.UseEnglish();
        var english = await host.Page(url);

        foreach (var id in new[] { "book-previous", "book-next" })
        {
            var button = german.ById(id);
            Assert.Equal("button", button.LocalName);
            Assert.Equal("button", button.GetAttribute("type"));
            var name = button.GetAttribute("aria-label") ?? button.Text();
            Assert.NotEmpty(name);
            Assert.NotEqual(name, english.ById(id).GetAttribute("aria-label") ?? english.ById(id).Text());
            Assert.Null(button.Closest("ol.book"));
        }

        Assert.Equal("polite", german.ById("book-status").GetAttribute("aria-live"));
    }

    // The script names a scrollable page with this template, so it has to be served and translated.
    [Fact]
    public async Task Book_RegionLabelTemplate_NamesThePageInBothLanguages()
    {
        var (site, host, url) = await Open();
        using var _ = site;

        var german = (await host.Page(url)).ById("book-status").GetAttribute("data-region");
        host.Client.UseEnglish();
        var english = (await host.Page(url)).ById("book-status").GetAttribute("data-region");

        Assert.Contains("{0}", german);
        Assert.Contains("{0}", english);
        Assert.NotEqual("BookPageRegion", english);
        Assert.NotEqual(german, english);
    }

    // Paper gets every sheet in full, without the pager.
    [Fact]
    public async Task BookCss_Print_ShowsAllSheetsUnclippedWithoutControls()
    {
        var (site, host, url) = await Open();
        using var _ = site;
        var document = await host.Page(url);
        var print = Blocks(await Asset(host, "/css/book.css"))
            .Where(b => Regex.IsMatch(b.Selector, @"^@media\s+print$"))
            .SelectMany(b => Blocks(b.Body))
            .ToList();
        var controls = document.QuerySelector(".book-controls")!;
        controls.RemoveAttribute("hidden");
        document.QuerySelector("ol.book")!.ClassList.Add("is-paged");
        var sheet = document.QuerySelector("ol.book > li.sheet")!;
        sheet.SetAttribute("hidden", "");
        var leaf = sheet.QuerySelector(".leaf")!;

        Assert.Equal("none", Effective(print, controls, "display"));
        Assert.Equal("flex", Effective(print, sheet, "display"));
        Assert.Equal("visible", Effective(print, leaf, "overflow-y"));
        Assert.Equal("auto", Effective(print, leaf, "aspect-ratio"));
    }

    // T27: without script the list stays complete and no dead buttons are shown.
    [Fact]
    public async Task Book_ControlsWithoutScript_AreHidden()
    {
        var (site, host, url) = await Open();
        using var _ = site;

        var document = await host.Page(url);
        var rules = await PageRules(host, document);

        foreach (var id in new[] { "book-previous", "book-next" })
        {
            var hidden = document.ById(id).Closest("[hidden]");
            Assert.True(hidden is not null, $"{id} is visible without script");
            Assert.Contains(Effective(rules, hidden!, "display"), new[] { null, "none" });
        }

        Assert.Empty(document.QuerySelectorAll("ol.book > li.sheet[hidden]"));
    }

    // T28: "page x of y" in both languages, filled in by the script.
    [Fact]
    public async Task Book_StatusTemplates_SayPageOfTotalInBothLanguages()
    {
        var (site, host, url) = await Open();
        using var _ = site;

        var german = (await host.Page(url)).ById("book-status");
        host.Client.UseEnglish();
        var english = (await host.Page(url)).ById("book-status");

        foreach (var (attribute, places) in new[] { ("data-one", 2), ("data-two", 3) })
        {
            foreach (var status in new[] { german, english })
            {
                var template = status.GetAttribute(attribute);
                Assert.NotNull(template);
                Assert.All(Enumerable.Range(0, places), i => Assert.Contains($"{{{i}}}", template));
            }

            Assert.NotEqual(german.GetAttribute(attribute), english.GetAttribute(attribute));
        }
    }

    // T29: the library card rule ".book" must not reach the open book.
    [Theory]
    [InlineData("overflow-y", "visible")]
    [InlineData("align-items", "stretch|normal")]
    [InlineData("border-radius", "0")]
    public async Task BookList_LibraryCardStyle_IsNotApplied(string property, string allowed)
    {
        var (site, host, url) = await Open();
        using var _ = site;
        var document = await host.Page(url);
        var list = document.QuerySelector("ol.book");
        Assert.NotNull(list);

        var value = Effective(await PageRules(host, document), list!, property);

        Assert.True(value is null || allowed.Split('|').Contains(value), $"ol.book gets {property}: {value}");
    }

    // T30: one shape for every page; long text scrolls inside it instead of stretching or being cut.
    [Fact]
    public async Task BookPages_AllKinds_KeepOneSizeAndScrollLongText()
    {
        var (site, host, url) = await Open();
        using var _ = site;
        var document = await host.Page(url);
        var rules = await PageRules(host, document);
        var leaves = document.QuerySelectorAll("ol.book > li.sheet > .leaf").ToArray();
        Assert.NotEmpty(leaves);

        Assert.Single(leaves.Select(l => Effective(rules, l, "aspect-ratio")).Distinct());
        Assert.All(leaves, leaf =>
        {
            Assert.NotNull(Effective(rules, leaf, "aspect-ratio"));
            var overflow = Effective(rules, leaf, "overflow-y");
            Assert.True(overflow is "auto" or "scroll", $".leaf overflow-y is {overflow ?? "not set"}");
        });
    }

    // T31: "display:flex" on a sheet would otherwise beat the hidden attribute.
    [Fact]
    public async Task BookSheet_HiddenByThePager_IsNotDisplayed()
    {
        var (site, host, url) = await Open();
        using var _ = site;
        var document = await host.Page(url);
        var rules = await PageRules(host, document);
        document.QuerySelector("ol.book")!.ClassList.Add("is-paged");
        var sheet = document.QuerySelector("ol.book > li.sheet")!;
        sheet.SetAttribute("hidden", "");

        var display = Effective(rules, sheet, "display");

        Assert.True(display is null or "none", $"a hidden sheet has display: {display}");
    }

    // T32: previous/next, keys, one spread, single page below 800 px, reduced motion.
    [Theory]
    [InlineData("is-paged")]
    [InlineData("hidden")]
    [InlineData("book-previous")]
    [InlineData("book-next")]
    [InlineData("book-status")]
    [InlineData("disabled")]
    [InlineData("ArrowLeft")]
    [InlineData("ArrowRight")]
    [InlineData("PageUp")]
    [InlineData("PageDown")]
    [InlineData("Home")]
    [InlineData("End")]
    [InlineData("ctrlKey")]
    [InlineData("800px")]
    [InlineData("prefers-reduced-motion")]
    [InlineData("setTimeout")]
    public async Task BookScript_Pager_Handles(string token)
    {
        var (site, host, _) = await Open();
        using var __ = site;

        var script = await Asset(host, "/js/book.js");

        Assert.True(Regex.IsMatch(script, $@"(?<![\w-]){Regex.Escape(token)}(?![\w-])"), $"book.js never uses {token}");
    }

    // T26
    [Fact]
    public async Task BookScript_Source_UsesNoStorageNetworkOrEvalApis()
    {
        var (site, host, _) = await Open();
        using var __ = site;

        var script = await Asset(host, "/js/book.js");

        // An empty script would pass the checks below, so the pager has to be there.
        Assert.Contains("is-paged", script);
        Assert.All(
            new[] { "localStorage", "sessionStorage", "fetch", "XMLHttpRequest", "eval", "innerHTML", "http:" },
            api => Assert.DoesNotContain(api, script));
    }

    // T25
    [Fact]
    public async Task BookCss_ReducedMotion_DisablesTransforms()
    {
        var (site, host, _) = await Open();
        using var __ = site;

        var css = await Asset(host, "/css/book.css");

        Assert.Contains("rotateY", css);
        var reduced = Blocks(css).Where(b => Regex.IsMatch(b.Selector, @"prefers-reduced-motion\s*:\s*reduce")).ToArray();
        Assert.NotEmpty(reduced);
        Assert.Matches(@"transform\s*:\s*none", string.Concat(reduced.Select(b => b.Body)));
    }

    // T33: a changed file must not be served from an old browser cache.
    [Theory]
    [InlineData("link[rel=stylesheet][href*='book.css']", "href", "/css/book.css")]
    [InlineData("script[src*='book.js']", "src", "/js/book.js")]
    public async Task Book_AssetLinks_CarryAVersion(string selector, string attribute, string path)
    {
        var (site, host, url) = await Open();
        using var _ = site;

        var link = (await host.Page(url)).QuerySelector(selector)?.GetAttribute(attribute);

        Assert.Matches($"^{Regex.Escape(path)}\\?v=[^&]+$", link);
        Assert.NotEmpty(await host.Client.GetStringAsync(link));
    }

    // T34: the German site addresses the reader formally.
    [Fact]
    public async Task Book_UnavailableInGerman_UsesSie()
    {
        using var site = new StoreTestSite();
        var id = site.Add("preschool", "fox", "The Fox", body: "Too short.");
        var host = site.Open();

        var message = (await host.Page($"/stories/{id}/book")).ById("book-unavailable").Text();

        Assert.DoesNotMatch(@"(?i)\b(du|dich|dir|dein\w*|kannst)\b", message);
        Assert.Matches(@"\bSie\b", message);
    }
}
