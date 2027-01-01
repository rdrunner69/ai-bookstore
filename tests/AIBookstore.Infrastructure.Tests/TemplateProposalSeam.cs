using System.Collections;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AIBookstore.Application.Logging;
using AIBookstore.Application.Stories;
using AIBookstore.Infrastructure.Logging;
using AIBookstore.Infrastructure.Stories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AIBookstore.Infrastructure.Tests;

// The types of #52 do not exist yet, so they are found by name: a missing one fails an assertion
// instead of breaking the build.
internal static class Seam
{
    private static readonly Assembly[] Assemblies =
        [typeof(StoryParser).Assembly, typeof(DependencyInjection).Assembly];

    public static Type Type(string name)
    {
        var type = Assemblies.SelectMany(a => a.GetTypes()).FirstOrDefault(t => t.Name == name && t.IsPublic);
        Assert.True(type is not null, $"Missing seam: public type {name}");
        return type!;
    }

    public static void AddTemplateProposals(IServiceCollection services, string draftPath) =>
        Extension("AddTemplateProposals", typeof(string)).Invoke(null, [services, draftPath]);

    public static void AddAiClient(IServiceCollection services, IConfiguration configuration) =>
        Extension("AddAiClient", typeof(IConfiguration)).Invoke(null, [services, configuration]);

    private static MethodInfo Extension(string name, System.Type second)
    {
        var method = Assemblies[1].GetTypes()
            .Where(t => t.IsPublic)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .FirstOrDefault(m => m.Name == name
                && m.GetParameters().Select(p => p.ParameterType)
                    .SequenceEqual([typeof(IServiceCollection), second]));
        Assert.True(method is not null,
            $"Missing seam: {name}(this IServiceCollection, {second.Name}) in Infrastructure");
        return method!;
    }

    public static async Task<object?> Call(object target, Type contract, string method, params object?[] args)
    {
        var info = contract.GetMethod(method);
        Assert.True(info is not null, $"Missing seam: {contract.Name}.{method}");
        try
        {
            var task = (Task)info!.Invoke(target, args)!;
            await task;
            return task.GetType().GetProperty("Result")?.GetValue(task);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw ex.InnerException;
        }
    }

    public static object? Get(object target, string property)
    {
        var info = target.GetType().GetProperty(property);
        Assert.True(info is not null, $"Missing seam: {target.GetType().Name}.{property}");
        return info!.GetValue(target);
    }
}

// Stands in for IAiClient. Records what was sent and answers from the data it was given.
public class FakeAi : DispatchProxy
{
    public List<(string Instruction, string Data, string Schema)> Calls { get; } = new();
    public Func<string, string> Respond { get; set; } = _ => "{\"edits\":[]}";

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        var call = ((string)args![0]!, (string)args[1]!, (string)args[2]!);
        Calls.Add(call);
        return Task.FromResult(Respond(call.Item2));
    }

    public static (object Client, FakeAi Fake) Create(Type contract)
    {
        var create = typeof(DispatchProxy).GetMethods()
            .Single(m => m.Name == "Create" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0)
            .MakeGenericMethod(contract, typeof(FakeAi));
        var proxy = create.Invoke(null, null)!;
        return (proxy, (FakeAi)proxy);
    }
}

// One proposed edit. Without a context it is the name form ("occurrences":"all").
internal sealed record Edit(string Original, string Token, string? Context = null, int? Occurrence = null)
{
    private static readonly JsonSerializerOptions Options =
        new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static string Json(params Edit[] edits) =>
        JsonSerializer.Serialize(new
        {
            edits = edits.Select(e => new
            {
                original = e.Original,
                token = e.Token,
                occurrences = e.Context is null ? "all" : null,
                context = e.Context,
                occurrence = e.Occurrence
            })
        }, Options);
}

// A library and a drafts folder in a temp directory, wired through the real registrations.
internal sealed class TemplateSite : IDisposable
{
    public const string Key = "class1-4/story-7";

    private readonly string _temp = Path.Combine(Path.GetTempPath(), "proposal-" + Guid.NewGuid().ToString("N"));

    public string Library => Path.Combine(_temp, "library");
    public string Drafts => Path.Combine(_temp, "templates-draft");
    public string Temp => _temp;
    public string DraftFile => Path.Combine(Drafts, "class1-4", "story-7.txt");
    public CollectingSink Sink { get; } = new();

    private ServiceProvider? _provider;
    private FakeAi? _ai;

    public TemplateSite()
    {
        Directory.CreateDirectory(Path.Combine(Library, "class1-4"));
        Directory.CreateDirectory(Drafts);
    }

    public string SourceFile => Path.Combine(Library, "class1-4", "story-7.txt");

    public static string Header(string language = "en", string newline = "\n") =>
        string.Join(newline, "TITLE: The Lantern", "TAGS: adventure", "AGE: class1-4", $"LANG: {language}", "---", "");

    public void Write(string body, string language = "en", string newline = "\n") =>
        File.WriteAllBytes(SourceFile, Encoding.UTF8.GetBytes(Header(language, newline) + body));

    public FakeAi Ai
    {
        get
        {
            Build();
            return _ai!;
        }
    }

    private void Build()
    {
        if (_provider is not null) return;

        var contract = Seam.Type("IAiClient");
        var (client, fake) = FakeAi.Create(contract);
        var services = Services();
        services.AddSingleton(contract, client);
        Seam.AddTemplateProposals(services, Drafts);
        _provider = services.BuildServiceProvider();
        _ai = fake;
    }

    public IServiceCollection Services()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Logging:Mode"] = "Debug" })
            .Build();
        var services = new ServiceCollection().AddAppLogging(config, Sink);
        services.AddStoryCatalog(Library);
        return services;
    }

    public async Task<object> Propose(string protagonist = "Lena", string key = Key)
    {
        Build();
        var contract = Seam.Type("ITemplateProposalService");
        using var scope = _provider!.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService(contract);
        var result = await Seam.Call(service, contract, "ProposeAsync", key, protagonist, CancellationToken.None);
        Assert.NotNull(result);
        return result!;
    }

    // For answers that must be accepted: a refusal fails an assertion.
    public async Task<object> Accepted(string protagonist = "Lena")
    {
        object? proposal = null;
        var error = await Record.ExceptionAsync(async () => proposal = await Propose(protagonist));
        Assert.True(error is null, $"Expected a draft, got {error?.GetType().Name}: {error?.Message}");
        return proposal!;
    }

    public static string[] WarningCodes(object proposal) =>
        ((IEnumerable)Seam.Get(proposal, "Warnings")!)
            .Cast<object>()
            .Select(w => Seam.Get(w, "Code")!.ToString()!)
            .ToArray();

    // The bytes after the header's "---" line.
    public static byte[] BodyBytes(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var at = bytes.AsSpan().IndexOf("---"u8);
        Assert.True(at >= 0, "No header separator");
        var end = Array.IndexOf(bytes, (byte)'\n', at);
        return bytes[(end + 1)..];
    }

    public FileStoryCatalog DraftCatalog(bool allowDrafts) =>
        new(Drafts, _provider!.GetRequiredService<ILogService<FileStoryCatalog>>(), allowDrafts);

    public string[] AllFiles() =>
        Directory.GetFiles(_temp, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(_temp, f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToArray();

    public void Dispose()
    {
        _provider?.Dispose();
        Directory.Delete(_temp, recursive: true);
    }
}
