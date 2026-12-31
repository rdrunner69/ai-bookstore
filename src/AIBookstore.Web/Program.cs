using AIBookstore.Infrastructure;
using AIBookstore.Infrastructure.Logging;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddAppLogging(builder.Configuration);
var cs = builder.Configuration.GetConnectionString("Default");
if (!string.IsNullOrWhiteSpace(cs)) builder.Services.AddInfrastructure(cs);
var app = builder.Build();
// Inbound; path only, hidden in Low. The logger must be passed in: the static Log.Logger is left silent.
app.UseSerilogRequestLogging(o => o.Logger = app.Services.GetRequiredService<Serilog.ILogger>());

app.MapGet("/", () => "Hello World!");

app.Run();

public partial class Program { }
