using AIBookstore.Infrastructure;
using AIBookstore.Infrastructure.Logging;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddAppLogging(builder.Configuration);
var cs = builder.Configuration.GetConnectionString("Default");
if (!string.IsNullOrWhiteSpace(cs)) builder.Services.AddInfrastructure(cs);

// Stories come from files, so the site works without a database. The default is the
// story-library folder next to the repository (content root is src/AIBookstore.Web).
var libraryPath = builder.Configuration["Stories:LibraryPath"];
if (string.IsNullOrWhiteSpace(libraryPath)) libraryPath = Path.Combine("..", "..", "..", "story-library");
builder.Services.AddStoryCatalog(Path.GetFullPath(libraryPath, builder.Environment.ContentRootPath));
builder.Services.AddControllersWithViews();

var app = builder.Build();
// Inbound; path only, hidden in Low. The logger must be passed in: the static Log.Logger is left silent.
app.UseSerilogRequestLogging(o => o.Logger = app.Services.GetRequiredService<Serilog.ILogger>());

app.MapControllers();

app.Run();

public partial class Program { }
