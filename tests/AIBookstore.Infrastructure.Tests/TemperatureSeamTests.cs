using System.Net;
using System.Text;
using System.Text.Json;
using AIBookstore.Application.Stories;
using AIBookstore.Infrastructure.Logging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AIBookstore.Infrastructure.Tests;

// #65 slice 3a, design tests 1-5: temperature on the IAiClient seam.
public class TemperatureSeamTests
{
    private const string Schema = "{\"type\":\"object\"}";

    private sealed class Stub : HttpMessageHandler
    {
        public List<string> Bodies { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Bodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"message\":{\"content\":\"{}\"}}", Encoding.UTF8, "application/json")
            };
        }
    }

    // A client written before the seam: only the old method.
    private sealed class FixedClient : IAiClient
    {
        public List<(string Instruction, string Data, string Schema)> Calls { get; } = new();

        public Task<string> CompleteJsonAsync(
            string instruction, string data, string schema, CancellationToken ct = default)
        {
            Calls.Add((instruction, data, schema));
            return Task.FromResult("{\"ok\":true}");
        }
    }

    private static ServiceProvider Ollama(Stub stub)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Logging:Mode"] = "Debug",
                ["Ollama:BaseUrl"] = "http://localhost:11434",
                ["Ollama:Model"] = "test-model"
            })
            .Build();
        var services = new ServiceCollection().AddAppLogging(config, new CollectingSink());
        services.ConfigureHttpClientDefaults(b => b.ConfigurePrimaryHttpMessageHandler(() => stub));
        Seam.AddAiClient(services, config);
        return services.BuildServiceProvider();
    }

    private static Task<object?> CompleteAt(object client, double temperature) =>
        Seam.Call(client, typeof(IAiClient), "CompleteJsonAtAsync",
            "instruction-marker", "data-marker", Schema, temperature, CancellationToken.None);

    private static double SentTemperature(string body)
    {
        using var json = JsonDocument.Parse(body);
        return json.RootElement.GetProperty("options").GetProperty("temperature").GetDouble();
    }

    // T1
    [Theory]
    [InlineData(0.0)]
    [InlineData(0.7)]
    [InlineData(2.0)]
    public async Task CompleteJsonAtAsync_Temperature_IsSentToOllama(double temperature)
    {
        var stub = new Stub();
        using var provider = Ollama(stub);

        await CompleteAt(provider.GetRequiredService<IAiClient>(), temperature);

        var body = Assert.Single(stub.Bodies);
        Assert.Equal(temperature, SentTemperature(body));
        Assert.Contains("data-marker", body);
    }

    // T2: guard for the old method; it holds before the change and must keep holding.
    [Fact]
    public async Task CompleteJsonAsync_Default_SendsTemperatureZero()
    {
        var stub = new Stub();
        using var provider = Ollama(stub);

        await provider.GetRequiredService<IAiClient>().CompleteJsonAsync("i", "d", Schema);

        Assert.Equal(0, SentTemperature(Assert.Single(stub.Bodies)));
    }

    // T3
    [Theory]
    [InlineData(-0.1)]
    [InlineData(2.1)]
    [InlineData(double.NaN)]
    public async Task CompleteJsonAtAsync_TemperatureOutOfRange_ThrowsAndSendsNothing(double temperature)
    {
        var stub = new Stub();
        using var provider = Ollama(stub);
        var client = provider.GetRequiredService<IAiClient>();

        Assert.True(typeof(IAiClient).GetMethod("CompleteJsonAtAsync") is not null,
            "Missing seam: IAiClient.CompleteJsonAtAsync");
        var error = await Record.ExceptionAsync(() => CompleteAt(client, temperature));

        Assert.IsType<ArgumentOutOfRangeException>(error);
        Assert.Empty(stub.Bodies);
    }

    // T4
    [Fact]
    public async Task CompleteJsonAtAsync_NonOverridingClientAtZero_UsesCompleteJsonAsync()
    {
        var client = new FixedClient();

        var result = await CompleteAt(client, 0);

        Assert.Equal("{\"ok\":true}", result);
        Assert.Equal(("instruction-marker", "data-marker", Schema), Assert.Single(client.Calls));
    }

    // T5
    [Fact]
    public async Task CompleteJsonAtAsync_NonOverridingClientAboveZero_Throws()
    {
        var client = new FixedClient();

        Assert.True(typeof(IAiClient).GetMethod("CompleteJsonAtAsync") is not null,
            "Missing seam: IAiClient.CompleteJsonAtAsync");
        var error = await Record.ExceptionAsync(() => CompleteAt(client, 0.7));

        Assert.IsType<NotSupportedException>(error);
        Assert.Empty(client.Calls);
    }
}
