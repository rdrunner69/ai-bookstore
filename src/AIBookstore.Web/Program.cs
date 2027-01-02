using AIBookstore.Infrastructure;
using AIBookstore.Infrastructure.Logging;
using AIBookstore.Infrastructure.Pictures;
using AIBookstore.Web;
using AIBookstore.Web.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddAppLogging(builder.Configuration);
var cs = builder.Configuration.GetConnectionString("Default");
// Database and accounts; both are off without a connection string.
builder.Services.AddAccounts(builder.Configuration, builder.Environment.IsDevelopment(), cs);
// Order pictures need accounts. A storage root inside the site or the repository stops the startup here.
if (!string.IsNullOrWhiteSpace(cs))
{
    builder.Services.AddPictureProcessing()
        .AddStorage(builder.Configuration, builder.Environment.ContentRootPath, builder.Environment.WebRootPath);
}

// Stories come from files, so the site works without a database. The default is the
// story-library folder next to the repository (content root is src/AIBookstore.Web).
var libraryPath = builder.Configuration["Stories:LibraryPath"];
if (string.IsNullOrWhiteSpace(libraryPath)) libraryPath = Path.Combine("..", "..", "..", "story-library");

// Personalised templates. Stories in or under a folder named templates-draft are unapproved:
// the catalog only serves them in Development, whichever setting leads there.
var templatePath = builder.Configuration["Stories:TemplatePath"];
templatePath = string.IsNullOrWhiteSpace(templatePath)
    ? null
    : Path.GetFullPath(templatePath, builder.Environment.ContentRootPath);

var development = builder.Environment.IsDevelopment();
builder.Services.AddStoryCatalog(
    Path.GetFullPath(libraryPath, builder.Environment.ContentRootPath), templatePath, allowDrafts: development,
    // Translations; by default the folder beside the library (StoryTool translate writes there).
    variantPath: builder.Configuration["Stories:VariantPath"] is { Length: > 0 } variants
        ? Path.GetFullPath(variants, builder.Environment.ContentRootPath)
        : null);
builder.Services.AddBooks();
builder.Services.AddLocalization(o => o.ResourcesPath = "Resources");
builder.Services.AddControllersWithViews();

// German unless the culture cookie says otherwise: no Accept-Language, route or query provider.
builder.Services.Configure<RequestLocalizationOptions>(o =>
{
    var cultures = SiteCultures.All.ToArray();
    o.SetDefaultCulture(SiteCultures.German).AddSupportedCultures(cultures).AddSupportedUICultures(cultures);
    o.RequestCultureProviders = [new CookieRequestCultureProvider()];
});

// App Service ends TLS at its front end and reports the original scheme in X-Forwarded-Proto.
// The header is trusted only there, where the app cannot be reached around the front end.
var appService = !string.IsNullOrEmpty(builder.Configuration["WEBSITE_SITE_NAME"]);
if (appService)
{
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
        o.KnownNetworks.Clear();
        o.KnownProxies.Clear();
    });
    if (string.IsNullOrEmpty(builder.Configuration["https_port"]))
    {
        builder.Services.AddHttpsRedirection(o => o.HttpsPort = 443);
    }
}

// The antiforgery cookie is HTTPS only, so forms fail over plain HTTP outside Development.
if (!development) builder.Services.AddAntiforgery(o => o.Cookie.SecurePolicy = CookieSecurePolicy.Always);

var app = builder.Build();
var accounts = app.Services.GetRequiredService<AccountsFeature>().Enabled;
// Local use: the start script asks for the schema to be created or updated.
if (accounts && development && app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

if (appService) app.UseForwardedHeaders();
// Inbound; path only, hidden in Low. The logger must be passed in: the static Log.Logger is left silent.
app.UseSerilogRequestLogging(o => o.Logger = app.Services.GetRequiredService<Serilog.ILogger>());

// Before the error handlers, so that error pages keep the chosen language.
app.UseRequestLocalization();
// Development keeps the developer exception page.
if (!development) app.UseExceptionHandler("/error/500");
app.UseStatusCodePagesWithReExecute("/error/{0}");

if (!development)
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

// wwwroot holds the book style and script.
app.UseStaticFiles();

if (accounts)
{
    app.UseAuthentication();
    app.UseAuthorization();
}
else
{
    app.Use((context, next) =>
    {
        if (!context.Request.Path.StartsWithSegments("/account")) return next(context);
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return Task.CompletedTask;
    });
}

app.MapControllers();

app.Run();

public partial class Program { }
