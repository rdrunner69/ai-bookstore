using AIBookstore.Application.Stories;
using AIBookstore.Application.Writing;
using AIBookstore.Infrastructure;
using AIBookstore.Infrastructure.Logging;
using AIBookstore.Infrastructure.Stories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StoryTool;

// Run StoryTool --help for the commands. The logic is in StoryToolApp.
var root = new DirectoryInfo(Directory.GetCurrentDirectory());
while (root is not null && !File.Exists(Path.Combine(root.FullName, "AIBookstore.sln")))
{
    root = root.Parent;
}

var config = new ConfigurationBuilder().AddEnvironmentVariables().Build();
var library = config["StoryLibrary:Path"]
    ?? (root is null ? null : Path.Combine(root.FullName, "..", "story-library"));
var variants = config["StoryLibrary:VariantPath"] is { Length: > 0 } chosen
    ? chosen
    : library is null ? null : FileStoryCatalog.DefaultVariantPath(library);

// Titles and text of translations need more than the console code page.
Console.OutputEncoding = System.Text.Encoding.UTF8;

var providers = new List<ServiceProvider>();
using var cancellation = new CancellationTokenSource();
try
{
    return await StoryToolApp.RunAsync(
        args, Console.Out, Console.Error, Catalog, ProposeAsync, Translation, Writing, cancellation.Token);
}
finally
{
    foreach (var provider in providers)
    {
        await provider.DisposeAsync();
    }
}

IStoryCatalog? Catalog()
{
    if (!Directory.Exists(library))
    {
        return null;
    }

    var services = new ServiceCollection().AddAppLogging(config);
    services.AddStoryCatalog(library, variantPath: variants);
    var provider = services.BuildServiceProvider();
    providers.Add(provider);
    return provider.GetRequiredService<IStoryCatalog>();
}

TranslationSetup? Translation()
{
    if (library is null || variants is null)
    {
        return null;
    }

    // A story is translated in small pieces, so a small context keeps the model on the GPU.
    var settings = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Ollama:ContextSize"] = "8192" })
        .AddEnvironmentVariables()
        .Build();
    var services = new ServiceCollection().AddAppLogging(settings);
    services.AddAiClient(settings);
    var provider = services.BuildServiceProvider();
    providers.Add(provider);
    return new TranslationSetup(
        provider.GetRequiredService<IAiClient>(), new StoryVariantWriter(library, variants));
}

WriteSetup? Writing()
{
    if (library is null || variants is null)
    {
        return null;
    }

    // Ctrl+C stops a write cleanly, so that the resume line is still printed.
    Console.CancelKeyPress += (_, pressed) =>
    {
        pressed.Cancel = true;
        cancellation.Cancel();
    };

    var settings = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Ollama:ContextSize"] = "8192" })
        .AddEnvironmentVariables()
        .Build();
    var services = new ServiceCollection().AddAppLogging(settings);
    services.AddAiClient(settings);
    services.AddStoryWriter(settings);
    services.AddSingleton(new StoryWriterOptions
    {
        AttemptFinished = attempt => Console.Error.WriteLine(StoryToolApp.AttemptLine(attempt))
    });

    var provider = services.BuildServiceProvider();
    providers.Add(provider);

    var model = settings["Ollama:Model"] is { Length: > 0 } name ? name : DependencyInjection.DefaultAiModel;

    // Built only for --provider claude. The API key comes from the environment or from user secrets.
    IStoryWriter ClaudeWriter(string claudeModel)
    {
        var secrets = new ConfigurationBuilder()
            .AddUserSecrets(typeof(StoryToolApp).Assembly, optional: true)
            .AddEnvironmentVariables()
            .Build();
        var paid = new ServiceCollection().AddAppLogging(secrets);
        paid.AddClaudeStoryWriter(secrets, claudeModel,
            attempt => Console.Error.WriteLine(StoryToolApp.AttemptLine(attempt)));
        var paidProvider = paid.BuildServiceProvider();
        providers.Add(paidProvider);
        return paidProvider.GetRequiredService<IStoryWriter>();
    }

    var output = settings["StoryWriter:OutputPath"] is { Length: > 0 } folder
        ? folder
        : Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(library)))!,
            "story-drafts");

    return new WriteSetup(
        provider.GetRequiredService<IStoryWriter>(), provider.GetRequiredService<IStoryGenreCatalog>(),
        output, [library, variants], TimeProvider.System)
    {
        LocalModel = model,
        Claude = ClaudeWriter
    };
}

async Task<int> ProposeAsync(string storyKey, string protagonist)
{
    if (root is null || library is null)
    {
        Console.Error.WriteLine("Run StoryTool from inside the repository.");
        return 2;
    }

    var drafts = Path.Combine(root.FullName, "docs", "templates-draft");
    var services = new ServiceCollection().AddAppLogging(config);
    services.AddStoryCatalog(library);
    services.AddAiClient(config);
    services.AddTemplateProposals(drafts);

    var provider = services.BuildServiceProvider();
    providers.Add(provider);
    await using var scope = provider.CreateAsyncScope();
    try
    {
        var proposal = await scope.ServiceProvider.GetRequiredService<ITemplateProposalService>()
            .ProposeAsync(storyKey, protagonist);

        Console.WriteLine($"Draft: {Path.Combine(drafts, proposal.DraftId + ".txt")}");
        Console.WriteLine($"Applied: {proposal.Edits.Count}, skipped: {proposal.Skipped.Count}");
        foreach (var edit in proposal.Edits)
        {
            Console.WriteLine($"  {Describe(edit)}");
        }

        foreach (var skipped in proposal.Skipped)
        {
            Console.WriteLine($"  SKIPPED {skipped.Reason}: {Describe(skipped.Edit)}");
        }

        foreach (var warning in proposal.Warnings)
        {
            Console.WriteLine($"  CHECK: {warning.Code} x{warning.Count}");
        }

        return 0;
    }
    catch (Exception ex) when (ex is TemplateProposalException or StoryNotFoundException
        or StoryFormatException or HttpRequestException or TaskCanceledException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

static string Describe(TemplateEdit edit)
{
    var where = edit.Context is null ? "all" : $"in \"{edit.Context}\""
        + (edit.Occurrence is { } n ? $" #{n}" : string.Empty);
    return $"{edit.Original} -> {edit.Token}  ({where})";
}
