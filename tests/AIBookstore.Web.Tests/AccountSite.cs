using System.Collections.Concurrent;
using System.Net;
using System.Text;
using AIBookstore.Infrastructure;
using AIBookstore.Infrastructure.Logging;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AIBookstore.Web.Tests;

/// <summary>Stands in for e-mail delivery and keeps the confirmation links.</summary>
public sealed class FakeEmailSender : IEmailSender<IdentityUser<Guid>>
{
    private readonly ConcurrentQueue<(string Email, string Link)> _confirmations = new();

    public IReadOnlyList<(string Email, string Link)> Confirmations => _confirmations.ToArray();

    public Task SendConfirmationLinkAsync(IdentityUser<Guid> user, string email, string confirmationLink)
    {
        _confirmations.Enqueue((email, confirmationLink));
        return Task.CompletedTask;
    }

    public Task SendPasswordResetLinkAsync(IdentityUser<Guid> user, string email, string resetLink) => Task.CompletedTask;

    public Task SendPasswordResetCodeAsync(IdentityUser<Guid> user, string email, string resetCode) => Task.CompletedTask;
}

/// <summary>The real application with its AppDbContext moved to an in-memory SQLite database.</summary>
public sealed class AccountSite : IDisposable
{
    public const string Password = "Sup3r-Geheim!Pw9";

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("aibookstore-accounts-");
    private readonly SqliteConnection _database;
    private readonly string _connectionString = $"Data Source=file:acc{Guid.NewGuid():N}?mode=memory&cache=shared";
    private readonly bool _production;

    public FakeEmailSender Mail { get; } = new();
    public WebTestHost Host { get; }

    public AccountSite(string environment = "Development", string mode = "Normal")
    {
        _production = environment != "Development";
        _database = new SqliteConnection(_connectionString);
        _database.Open();
        Host = WebTestHost.Start(mode, b =>
        {
            b.UseEnvironment(environment);
            // Only switches accounts on; the context below never talks to SQL Server.
            b.UseSetting("ConnectionStrings:Default", "Server=unused.invalid;Database=aibookstore;Integrated Security=true");
            b.UseSetting("DataProtection:KeyPath", Path.Combine(_root.FullName, "keys"));
            b.UseSetting("Stories:LibraryPath", Path.Combine(_root.FullName, "library"));
            b.UseSetting("https_port", "443");
            b.ConfigureTestServices(s =>
            {
                s.RemoveAll<DbContextOptions<AppDbContext>>();
                s.RemoveAll<DbContextOptions>();
                s.AddDbContext<AppDbContext>((sp, o) => o
                    .UseSqlite(_connectionString)
                    .AddInterceptors(sp.GetRequiredService<OutboundDbInterceptor>()));
                s.RemoveAll<IEmailSender<IdentityUser<Guid>>>();
                s.AddSingleton<IEmailSender<IdentityUser<Guid>>>(Mail);
            });
        });
        using var scope = Host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureCreated();
    }

    public Browser NewBrowser(bool english = false)
    {
        var client = _production ? Host.CreateClientFor("https://books.example") : Host.CreateNoRedirectClient();
        if (english) client.UseEnglish();
        return new Browser(client);
    }

    /// <summary>Registers, follows the confirmation link and signs in.</summary>
    public async Task<Browser> SignedIn(string email, bool english = false)
    {
        var browser = NewBrowser(english);
        await Register(browser, email);
        await Confirm(browser, email);
        var account = await browser.Login(email, Password);
        account.Document.ById("account-page");
        return browser;
    }

    public async Task Register(Browser browser, string email)
    {
        var done = await browser.Submit("/account/register", "register-form", RegisterFields(email));
        done.Document.ById("register-done");
    }

    public static Dictionary<string, string> RegisterFields(string email, string password = Password) => new()
    {
        ["email"] = email,
        ["password"] = password,
        ["confirmPassword"] = password,
        ["adult"] = "true"
    };

    public async Task Confirm(Browser browser, string email)
    {
        var sent = Assert.Single(Mail.Confirmations, c => c.Email == email);
        var link = new Uri(new Uri("https://localhost"), WebUtility.HtmlDecode(sent.Link));
        var page = await browser.Get(link.PathAndQuery);
        page.Document.ById("confirm-done");
    }

    /// <summary>Every row of a table, each value as text. Fails if the table does not exist.</summary>
    public List<Dictionary<string, string>> Rows(string table)
    {
        Assert.Contains(table, TableNames());
        using var command = _database.CreateCommand();
        command.CommandText = $"SELECT * FROM \"{table}\"";
        using var reader = command.ExecuteReader();
        var rows = new List<Dictionary<string, string>>();
        while (reader.Read())
        {
            rows.Add(Enumerable.Range(0, reader.FieldCount).ToDictionary(
                reader.GetName,
                i => reader.GetValue(i) is byte[] bytes
                    ? Encoding.UTF8.GetString(bytes)
                    : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture) ?? "",
                StringComparer.OrdinalIgnoreCase));
        }

        return rows;
    }

    public string[] TableNames()
    {
        using var command = _database.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table'";
        using var reader = command.ExecuteReader();
        var names = new List<string>();
        while (reader.Read()) names.Add(reader.GetString(0));
        return names.ToArray();
    }

    public string[] Columns(string table)
    {
        Assert.Contains(table, TableNames());
        using var command = _database.CreateCommand();
        command.CommandText = $"SELECT name FROM pragma_table_info('{table}')";
        using var reader = command.ExecuteReader();
        var names = new List<string>();
        while (reader.Read()) names.Add(reader.GetString(0));
        return names.ToArray();
    }

    public string DatabaseDump() => string.Join('\n',
        TableNames().SelectMany(Rows).SelectMany(r => r.Values));

    public void Dispose()
    {
        Host.Dispose();
        _database.Dispose();
        _root.Delete(recursive: true);
    }
}

public sealed record Visit(HttpStatusCode Status, string Path, IHtmlDocument Document, string Body, HttpResponseMessage Response);

/// <summary>A browser without JavaScript: keeps cookies, follows redirects and submits the page's own forms.</summary>
public sealed class Browser(HttpClient client)
{
    public HttpClient Client { get; } = client;

    /// <summary>Set-Cookie headers of every response so far.</summary>
    public List<string> SetCookies { get; } = [];

    public async Task<Visit> Get(string url) => await Follow(await Client.GetAsync(url));

    public async Task<Visit> Post(string url, IDictionary<string, string> fields) =>
        await Follow(await Client.PostAsync(url, new FormUrlEncodedContent(fields)));

    public async Task<Visit> Page(string url)
    {
        var visit = await Get(url);
        Assert.Equal(HttpStatusCode.OK, visit.Status);
        return visit;
    }

    public async Task<Visit> Submit(string pageUrl, string formTestId, IDictionary<string, string>? values = null) =>
        await Send((await Page(pageUrl)).Document.ById(formTestId), pageUrl, values);

    public async Task<Visit> Send(IElement form, string pageUrl, IDictionary<string, string>? values = null)
    {
        Assert.Equal("post", form.GetAttribute("method"), ignoreCase: true);
        var fields = StorePages.FormFields(form);
        foreach (var value in values ?? new Dictionary<string, string>()) fields[value.Key] = value.Value;
        return await Post(form.GetAttribute("action") ?? pageUrl, fields);
    }

    public Task<Visit> Login(string email, string password) =>
        Submit("/account/login", "login-form", new Dictionary<string, string> { ["email"] = email, ["password"] = password });

    public Task<Visit> AddChild(string nickname, int birthYear, string wording = "neutral", bool consent = true)
    {
        var values = new Dictionary<string, string>
        {
            ["nickname"] = nickname,
            ["birthYear"] = birthYear.ToString(),
            ["wording"] = wording
        };
        if (consent) values["consent"] = "true";
        return Submit("/account/children", "child-add-form", values);
    }

    private async Task<Visit> Follow(HttpResponseMessage response)
    {
        for (var hop = 0; ; hop++)
        {
            if (response.Headers.TryGetValues("Set-Cookie", out var cookies)) SetCookies.AddRange(cookies);
            if ((int)response.StatusCode is not (301 or 302 or 303) || hop == 5) break;
            var target = new Uri(response.RequestMessage!.RequestUri!, response.Headers.Location!);
            response = await Client.GetAsync(target.PathAndQuery);
        }

        var body = await response.Content.ReadAsStringAsync();
        return new Visit(response.StatusCode, response.RequestMessage!.RequestUri!.AbsolutePath,
            new HtmlParser().ParseDocument(body), body, response);
    }
}
