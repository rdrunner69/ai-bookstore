using System.Net;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using AIBookstore.Application;
using AIBookstore.Application.Logging;
using AIBookstore.Infrastructure.Logging;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Events;

namespace AIBookstore.Infrastructure.Tests;

// Issue #17: design tests T35-T38 and the Microsoft.AspNetCore override (section 1).
public class SecretProtectionTests
{
    private const string Marker = "MARKER-s3cr3t";

    private static ServiceProvider Build(CollectingSink sink, string mode,
        Action<IServiceCollection>? extra = null)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Logging:Mode"] = mode })
            .Build();
        var services = new ServiceCollection().AddAppLogging(config, sink);
        extra?.Invoke(services);
        return services.BuildServiceProvider();
    }

    // Everything a sink could write for an event.
    private static string AllText(LogEvent e) => string.Join("\n",
        new[] { e.MessageTemplate.Text, e.RenderMessage(), e.Exception?.ToString() ?? "" }
            .Concat(e.Properties.Select(p => $"{p.Key}={p.Value}")));

    private static void AssertNoMarker(CollectingSink sink) =>
        Assert.All(sink.Events, e => Assert.DoesNotContain(Marker, AllText(e)));

    private static List<LogEvent> Outbound(CollectingSink sink) =>
        sink.Events.Where(e =>
            e.Properties.TryGetValue("SourceContext", out var s) && s.ToString() == "\"AIBookstore.Outbound\"")
            .ToList();

    private static object? Value(LogEvent e, string name) => ((ScalarValue)e.Properties[name]).Value;

    // T35
    [Theory]
    [InlineData("Debug")]
    [InlineData("Verbose")]
    [InlineData("Normal")]
    [InlineData("Low")]
    public async Task AddSearchAndDuplicateKey_AnyMode_NoEventContainsStoredValues(string mode)
    {
        var sink = new CollectingSink();
        using var sp = Build(sink, mode);
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .UseLoggerFactory(sp.GetRequiredService<ILoggerFactory>())
            .AddInterceptors(sp.GetRequiredService<OutboundDbInterceptor>())
            .Options;
        using (var setup = new AppDbContext(options))
            setup.Database.EnsureCreated();
        sink.Events.Clear();

        static Story NewStory() => new()
        {
            Id = 1,
            Title = Marker + "-title",
            Tags = Marker + "-tags",
            BodyPreview = Marker + "-body",
            FilePath = Marker + "-path"
        };

        using (var db = new AppDbContext(options))
            await new EfStoryRepository(db).AddAsync(NewStory());
        using (var db = new AppDbContext(options))
            Assert.Single(await new EfStoryRepository(db).SearchAsync(Marker));
        using (var db = new AppDbContext(options))
            await Assert.ThrowsAsync<DbUpdateException>(() => new EfStoryRepository(db).AddAsync(NewStory()));

        // The calls were really captured, so the marker check is not vacuous.
        Assert.Equal(
            new[] { "INSERT Success", "SELECT Success", "INSERT Failure" },
            Outbound(sink).Select(e => $"{Value(e, "Operation")} {e.Properties["Outcome"]}"));
        AssertNoMarker(sink);
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly bool _fail;

        public StubHandler(bool fail) => _fail = fail;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (_fail)
                throw new HttpRequestException($"failed for {request.RequestUri} {request.Headers.Authorization}");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    // T36
    [Theory]
    [InlineData("Debug", false)]
    [InlineData("Debug", true)]
    [InlineData("Verbose", false)]
    [InlineData("Verbose", true)]
    [InlineData("Normal", false)]
    [InlineData("Normal", true)]
    [InlineData("Low", false)]
    [InlineData("Low", true)]
    public async Task HttpCall_AnyMode_NoEventContainsUrlSecretsOrAuthorization(string mode, bool fail)
    {
        var sink = new CollectingSink();
        using var sp = Build(sink, mode, s => s.AddHttpClient("stub")
            .ConfigurePrimaryHttpMessageHandler(() => new StubHandler(fail)));
        using var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient("stub");
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"http://user:{Marker}@stub.test/blob?sig={Marker}");
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + Marker);

        if (fail)
            await Assert.ThrowsAsync<HttpRequestException>(() => http.SendAsync(request));
        else
            (await http.SendAsync(request)).Dispose();

        var e = Assert.Single(Outbound(sink));
        Assert.Equal(fail ? "Failure" : "Success", e.Properties["Outcome"].ToString());
        Assert.Equal("GET /blob", Value(e, "Operation"));
        AssertNoMarker(sink);
    }

    // T37
    [Theory]
    [InlineData("Password")]
    [InlineData("Secret")]
    [InlineData("ClientSecret")]
    [InlineData("ApiKey")]
    [InlineData("Token")]
    [InlineData("AccessToken")]
    [InlineData("ConnectionString")]
    [InlineData("Authorization")]
    [InlineData("password")]
    [InlineData("APIKEY")]
    public void Info_DenylistedPropertyName_ValueIsMasked(string name)
    {
        var sink = new CollectingSink();
        using var sp = Build(sink, "Normal");
        var log = sp.GetRequiredService<ILogService<SecretProtectionTests>>();

        log.Info("Value {" + name + "}", Marker);

        var e = Assert.Single(sink.Events);
        Assert.Equal("***", Value(e, name));
        AssertNoMarker(sink);
    }

    // T37: names match exactly, so look-alikes keep their value.
    [Fact]
    public void Info_NameOnlyContainingDenylistedWord_ValueIsKept()
    {
        var sink = new CollectingSink();
        using var sp = Build(sink, "Normal");
        var log = sp.GetRequiredService<ILogService<SecretProtectionTests>>();

        log.Info("Values {TokenCount} {PasswordPolicy}", 12, "strict");

        var e = Assert.Single(sink.Events);
        Assert.Equal(12, Value(e, "TokenCount"));
        Assert.Equal("strict", Value(e, "PasswordPolicy"));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowWithMarker() =>
        throw new InvalidOperationException(Marker + " outer", new ArgumentException(Marker + " inner"));

    // T37
    [Fact]
    public void Error_ExceptionWithSecretMessage_MessageRemovedTypeAndStackKept()
    {
        var sink = new CollectingSink();
        using var sp = Build(sink, "Normal");
        var log = sp.GetRequiredService<ILogService<SecretProtectionTests>>();
        var boom = Record.Exception(ThrowWithMarker)!;
        boom.Data["key"] = Marker;

        log.Error(boom, "Import {ImportId} failed", 7);

        var e = Assert.Single(sink.Events);
        AssertNoMarker(sink);
        Assert.Null(e.Exception);
        Assert.Equal(LogEventLevel.Error, e.Level);
        Assert.Equal(7, Value(e, "ImportId"));
        Assert.True(e.Properties.ContainsKey("ExceptionDetail"), "ExceptionDetail property is missing");
        var detail = e.Properties["ExceptionDetail"].ToString();
        Assert.Contains(nameof(InvalidOperationException), detail);
        Assert.Contains(nameof(ArgumentException), detail);
        Assert.Contains(nameof(ThrowWithMarker), detail);
    }

    // T38
    [Fact]
    public void SourceTree_HasNoDirectHttpClientOrSensitiveDataLogging()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "AIBookstore.sln")))
            root = root.Parent;
        Assert.NotNull(root);
        var src = Path.Combine(root!.FullName, "src");
        var files = Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories)
            .Where(f => Path.GetExtension(f) is ".cs" or ".cshtml" or ".razor")
            .Where(f => !Path.GetRelativePath(src, f).Split(Path.DirectorySeparatorChar)
                .Any(part => part is "bin" or "obj"))
            .ToList();
        Assert.Contains(files, f => Path.GetFileName(f) == "LoggingSetup.cs");

        var forbidden = new Regex(
            @"new\s+(System\.Net\.Http\.)?HttpClient\s*[\(\{]|\bHttpClient\??\s+\w+\s*=\s*new\s*\(|EnableSensitiveDataLogging");
        var offenders = files.Where(f => forbidden.IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(src, f));

        Assert.Empty(offenders);
    }

    // Section 1: request-start events carry query strings. The Warning shows the category is not muted.
    [Theory]
    [InlineData("Debug")]
    [InlineData("Verbose")]
    [InlineData("Normal")]
    [InlineData("Low")]
    public void AspNetCoreRequestStart_AnyMode_InformationDroppedWarningKept(string mode)
    {
        var sink = new CollectingSink();
        using var sp = Build(sink, mode);
        var logger = sp.GetRequiredService<ILoggerFactory>()
            .CreateLogger("Microsoft.AspNetCore.Hosting.Diagnostics");

        logger.LogInformation("Request starting {Method} {Path}{QueryString}", "GET", "/", "?token=" + Marker);
        logger.LogWarning("Control warning");

        AssertNoMarker(sink);
        var e = Assert.Single(sink.Events);
        Assert.Equal("Control warning", e.RenderMessage());
    }
}
