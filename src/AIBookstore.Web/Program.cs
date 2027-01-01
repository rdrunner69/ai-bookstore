using AIBookstore.Infrastructure;
using AIBookstore.Infrastructure.Logging;
using Microsoft.AspNetCore.HttpOverrides;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddAppLogging(builder.Configuration);
var cs = builder.Configuration.GetConnectionString("Default");
if (!string.IsNullOrWhiteSpace(cs)) builder.Services.AddInfrastructure(cs);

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
    Path.GetFullPath(libraryPath, builder.Environment.ContentRootPath), templatePath, allowDrafts: development);
builder.Services.AddControllersWithViews();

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
if (appService) app.UseForwardedHeaders();
// Inbound; path only, hidden in Low. The logger must be passed in: the static Log.Logger is left silent.
app.UseSerilogRequestLogging(o => o.Logger = app.Services.GetRequiredService<Serilog.ILogger>());

if (!development)
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.MapControllers();

app.Run();

public partial class Program { }
