using System.Net;
using AngleSharp.Dom;

namespace AIBookstore.Web.Tests;

/// <summary>#50: children profiles with consent, minimal data, encryption and owner-only access.</summary>
public class ChildProfileTests
{
    private const string Email = "erika.muster@example.org";
    private const string OtherEmail = "otto.other@example.org";

    private static async Task<IElement[]> Children(Browser browser) =>
        (await browser.Page("/account/children")).Document.AllById("child-item");

    private static string[] Names(IElement[] items) => items.Select(i => i.ById("child-nickname").Text()).ToArray();

    // T16
    [Fact]
    public async Task ChildrenPage_BeforeAnyChild_AsksForConsentWithAnUntickedBox()
    {
        using var site = new AccountSite();
        var browser = await site.SignedIn(Email);

        var form = (await browser.Page("/account/children")).Document.ById("child-add-form");

        var box = Assert.IsAssignableFrom<AngleSharp.Html.Dom.IHtmlInputElement>(form.ById("child-consent"));
        Assert.Equal("checkbox", box.Type);
        Assert.Equal("consent", box.Name);
        Assert.False(box.IsChecked);
    }

    // T17: minimal fields; a birth year, never a birth date, name, photo or school.
    [Fact]
    public async Task ChildForm_AsksOnlyNicknameBirthYearWordingAndConsent()
    {
        using var site = new AccountSite();
        var browser = await site.SignedIn(Email);

        var form = (await browser.Page("/account/children")).Document.ById("child-add-form");

        var fields = form.QuerySelectorAll("input[name], select[name], textarea[name]")
            .Select(c => c.GetAttribute("name")!)
            .Where(n => n != "__RequestVerificationToken")
            .Distinct().Order(StringComparer.Ordinal);
        Assert.Equal(["birthYear", "consent", "nickname", "wording"], fields);
        Assert.Empty(form.QuerySelectorAll("input[type='date'], input[type='file']"));

        var columns = site.Columns("ChildProfiles");
        Assert.Contains("BirthYear", columns);
        Assert.Subset(
            new HashSet<string> { "Id", "OwnerId", "Nickname", "BirthYear", "Wording" },
            columns.ToHashSet());
    }

    // T18
    [Fact]
    public async Task AddChild_WithoutConsent_StoresNothing()
    {
        using var site = new AccountSite();
        var browser = await site.SignedIn(Email);

        var page = await browser.AddChild("Zibbelchen", 2020, consent: false);

        page.Document.ById("child-error");
        Assert.Empty(site.Rows("ChildProfiles"));
        Assert.Empty(site.Rows("ConsentRecords"));
        Assert.DoesNotContain("Zibbelchen", site.DatabaseDump());
    }

    // T19
    [Fact]
    public async Task AddChild_WithConsent_ShowsTheChildAndStoresTheNicknameEncrypted()
    {
        using var site = new AccountSite();
        var browser = await site.SignedIn(Email);

        await browser.AddChild("Zibbelchen", 2020, "girl");

        var child = Assert.Single(await Children(browser));
        Assert.Equal("Zibbelchen", child.ById("child-nickname").Text());
        Assert.Equal("2020", child.ById("child-birthyear").Text());
        var row = Assert.Single(site.Rows("ChildProfiles"));
        Assert.Equal("2020", row["BirthYear"]);
        Assert.NotEmpty(row["Nickname"]);
        Assert.DoesNotContain("Zibbelchen", site.DatabaseDump(), StringComparison.OrdinalIgnoreCase);
        var consent = Assert.Single(site.Rows("ConsentRecords"));
        Assert.NotEmpty(consent["Purpose"]);
        Assert.NotEmpty(consent["NoticeVersion"]);
        Assert.NotEmpty(consent["GivenAtUtc"]);
        Assert.Empty(consent["WithdrawnAtUtc"]);
    }

    // T20
    [Theory]
    [InlineData("", "2020", "neutral")]
    [InlineData("abcdefghijabcdefghijabcdefghijk", "2020", "neutral")]
    [InlineData("Mo", "2019-05-04", "neutral")]
    [InlineData("Mo", "2028", "neutral")]
    [InlineData("Mo", "1990", "neutral")]
    [InlineData("Mo", "2020", "dragon")]
    public async Task AddChild_InvalidValue_ShowsErrorAndStoresNothing(string nickname, string year, string wording)
    {
        using var site = new AccountSite();
        var browser = await site.SignedIn(Email);

        var page = await browser.Submit("/account/children", "child-add-form", new Dictionary<string, string>
        {
            ["nickname"] = nickname, ["birthYear"] = year, ["wording"] = wording, ["consent"] = "true"
        });

        page.Document.ById("child-error");
        Assert.Empty(site.Rows("ChildProfiles"));
    }

    // T21
    [Fact]
    public async Task AddChild_Seventh_IsRefused()
    {
        using var site = new AccountSite();
        var browser = await site.SignedIn(Email);
        for (var i = 1; i <= 6; i++) await browser.AddChild($"Child{i}", 2020);
        Assert.Equal(6, site.Rows("ChildProfiles").Count);

        var page = await browser.Page("/account/children");
        // The page may drop the form at the limit; a forged post must still be refused.
        var token = page.Document.QuerySelector("input[name='__RequestVerificationToken']")?.GetAttribute("value");
        Assert.NotNull(token);
        await browser.Post("/account/children", new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token!,
            ["nickname"] = "Child7", ["birthYear"] = "2020", ["wording"] = "neutral", ["consent"] = "true"
        });

        Assert.Equal(6, site.Rows("ChildProfiles").Count);
    }

    // T22
    [Fact]
    public async Task EditChild_NewValues_AreShownAndStillEncrypted()
    {
        using var site = new AccountSite();
        var browser = await site.SignedIn(Email);
        await browser.AddChild("Zibbelchen", 2020);
        var child = Assert.Single(await Children(browser));

        await browser.Send(child.ById("child-edit-form"), "/account/children/edit", new Dictionary<string, string>
        {
            ["nickname"] = "Wobblekin", ["birthYear"] = "2018", ["wording"] = "boy"
        });

        var edited = Assert.Single(await Children(browser));
        Assert.Equal("Wobblekin", edited.ById("child-nickname").Text());
        Assert.Equal("2018", edited.ById("child-birthyear").Text());
        Assert.Single(site.Rows("ChildProfiles"));
        Assert.DoesNotContain("Wobblekin", site.DatabaseDump(), StringComparison.OrdinalIgnoreCase);
    }

    // T23
    [Fact]
    public async Task DeleteChild_WithPassword_RemovesOnlyThatChild()
    {
        using var site = new AccountSite();
        var browser = await site.SignedIn(Email);
        await browser.AddChild("Zibbelchen", 2020);
        await browser.AddChild("Wobblekin", 2018);
        var first = Assert.Single(await Children(browser), i => i.ById("child-nickname").Text() == "Zibbelchen");

        await browser.Send(first.ById("child-delete-form"), "/account/children/delete",
            new Dictionary<string, string> { ["password"] = AccountSite.Password });

        Assert.Equal(["Wobblekin"], Names(await Children(browser)));
        Assert.Single(site.Rows("ChildProfiles"));
    }

    // T24
    [Fact]
    public async Task DeleteChild_WrongPassword_KeepsTheChild()
    {
        using var site = new AccountSite();
        var browser = await site.SignedIn(Email);
        await browser.AddChild("Zibbelchen", 2020);
        var child = Assert.Single(await Children(browser));

        var page = await browser.Send(child.ById("child-delete-form"), "/account/children/delete",
            new Dictionary<string, string> { ["password"] = "Wrong-Passw0rd!1" });

        page.Document.ById("child-error");
        Assert.Single(site.Rows("ChildProfiles"));
    }

    // T25
    [Fact]
    public async Task WithdrawConsent_DeletesTheChildrenAndRecordsTheTime()
    {
        using var site = new AccountSite();
        var browser = await site.SignedIn(Email);
        await browser.AddChild("Zibbelchen", 2020);

        await browser.Submit("/account/children", "consent-withdraw-form");

        Assert.Empty(await Children(browser));
        Assert.Empty(site.Rows("ChildProfiles"));
        Assert.NotEmpty(Assert.Single(site.Rows("ConsentRecords"))["WithdrawnAtUtc"]);
    }

    // T26
    [Fact]
    public async Task ChildrenPage_OtherUser_SeesNoForeignChild()
    {
        using var site = new AccountSite();
        var owner = await site.SignedIn(Email);
        await owner.AddChild("Zibbelchen", 2020);
        var other = await site.SignedIn(OtherEmail);

        var page = await other.Page("/account/children");

        Assert.Empty(page.Document.AllById("child-item"));
        Assert.DoesNotContain("Zibbelchen", page.Body);
    }

    // T27: a valid token of the attacker with the victim's child id.
    [Theory]
    [InlineData("child-edit-form", "/account/children/edit")]
    [InlineData("child-delete-form", "/account/children/delete")]
    public async Task ChangeChild_OfAnotherUser_Returns404AndChangesNothing(string formId, string path)
    {
        using var site = new AccountSite();
        var owner = await site.SignedIn(Email);
        await owner.AddChild("Zibbelchen", 2020);
        var victim = Assert.Single(await Children(owner)).ById(formId);
        var id = victim.QuerySelector("input[type='hidden'][name='id']")?.GetAttribute("value");
        Assert.False(string.IsNullOrEmpty(id));
        var before = Assert.Single(site.Rows("ChildProfiles"));
        var attacker = await site.SignedIn(OtherEmail);
        await attacker.AddChild("Mine", 2019);
        var own = Assert.Single(await Children(attacker)).ById(formId);

        var response = await attacker.Send(own, path, new Dictionary<string, string>
        {
            ["id"] = id!, ["nickname"] = "Hacked", ["birthYear"] = "2015", ["wording"] = "boy",
            ["password"] = AccountSite.Password
        });

        Assert.Equal(HttpStatusCode.NotFound, response.Status);
        Assert.DoesNotContain("Zibbelchen", response.Body);
        var after = Assert.Single(site.Rows("ChildProfiles"), r => r["Id"] == before["Id"]);
        Assert.Equal(before, after);
        Assert.Equal(["Zibbelchen"], Names(await Children(owner)));
    }

    // T28: ids travel in POST bodies, never in URLs.
    [Fact]
    public async Task ChildrenPage_NoLinkOrFormAddressContainsAChildId()
    {
        using var site = new AccountSite();
        var browser = await site.SignedIn(Email);
        await browser.AddChild("Zibbelchen", 2020);

        var page = await browser.Page("/account/children");

        var id = Assert.Single(site.Rows("ChildProfiles"))["Id"];
        var addresses = page.Document.QuerySelectorAll("a[href], form[action]")
            .Select(e => e.GetAttribute("href") ?? e.GetAttribute("action")!);
        Assert.DoesNotContain(addresses, a => a.Contains(id, StringComparison.OrdinalIgnoreCase));
    }
}
