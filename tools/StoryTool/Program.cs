using AIBookstore.Application.Stories;
using AIBookstore.Infrastructure;
using AIBookstore.Infrastructure.Logging;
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

var providers = new List<ServiceProvider>();
try
{
    return await StoryToolApp.RunAsync(args, Console.Out, Console.Error, Catalog, ProposeAsync);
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
    services.AddStoryCatalog(library);
    var provider = services.BuildServiceProvider();
    providers.Add(provider);
    return provider.GetRequiredService<IStoryCatalog>();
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
