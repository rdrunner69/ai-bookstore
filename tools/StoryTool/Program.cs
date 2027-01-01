using AIBookstore.Application.Stories;
using AIBookstore.Infrastructure;
using AIBookstore.Infrastructure.Logging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

// StoryTool propose <storyKey> <protagonist>
// Run from inside the repository. Overrides: StoryLibrary__Path, Ollama__BaseUrl, Ollama__Model.
if (args is not ["propose", var storyKey, var protagonist])
{
    Console.Error.WriteLine("Usage: StoryTool propose <storyKey> <protagonist>");
    return 2;
}

var root = new DirectoryInfo(Directory.GetCurrentDirectory());
while (root is not null && !File.Exists(Path.Combine(root.FullName, "AIBookstore.sln")))
{
    root = root.Parent;
}

if (root is null)
{
    Console.Error.WriteLine("Run StoryTool from inside the repository.");
    return 2;
}

var config = new ConfigurationBuilder().AddEnvironmentVariables().Build();
var library = config["StoryLibrary:Path"] ?? Path.Combine(root.FullName, "..", "story-library");
var drafts = Path.Combine(root.FullName, "docs", "templates-draft");

var services = new ServiceCollection().AddAppLogging(config);
services.AddStoryCatalog(library);
services.AddAiClient(config);
services.AddTemplateProposals(drafts);

await using var provider = services.BuildServiceProvider();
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

static string Describe(TemplateEdit edit)
{
    var where = edit.Context is null ? "all" : $"in \"{edit.Context}\""
        + (edit.Occurrence is { } n ? $" #{n}" : string.Empty);
    return $"{edit.Original} -> {edit.Token}  ({where})";
}
