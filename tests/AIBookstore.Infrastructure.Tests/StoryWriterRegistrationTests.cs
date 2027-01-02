using System.Reflection;
using AIBookstore.Application.Stories;
using AIBookstore.Application.Writing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AIBookstore.Infrastructure.Tests;

// #65 slice 3f, design test 51.
public class StoryWriterRegistrationTests
{
    // T51: With an AI client registered and no configuration, the writer and the default genres resolve.
    [Fact]
    public void AddStoryWriter_WithAiClient_ResolvesStoryWriter()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection().AddLogging();
        services.AddAiClient(configuration);

        // AddStoryWriter does not exist yet, so it is found by name.
        var register = typeof(DependencyInjection).GetMethod(
            "AddStoryWriter", BindingFlags.Public | BindingFlags.Static,
            [typeof(IServiceCollection), typeof(IConfiguration)]);
        Assert.True(register is not null,
            "Missing seam: AddStoryWriter(this IServiceCollection, IConfiguration) in DependencyInjection");
        register!.Invoke(null, [services, configuration]);

        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();

        Assert.IsType<StoryWriter>(scope.ServiceProvider.GetRequiredService<IStoryWriter>());
        Assert.NotEmpty(scope.ServiceProvider.GetRequiredService<IStoryGenreCatalog>().Genres);
    }
}
