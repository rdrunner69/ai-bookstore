using System.Net;
using System.Text;
using AIBookstore.Infrastructure.Logging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Events;

namespace AIBookstore.Infrastructure.Tests;

// #52 / design test 43: the Ollama client, with a stub in place of the network.
public class AiClientTests
{
    private const string Answer = "{\"edits\":[]}";

    private sealed class OllamaStub : HttpMessageHandler
    {
        public List<(Uri Uri, string Body)> Requests { get; } = new();

        public string? Reply { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            Requests.Add((request.RequestUri!, body));
            // Carries the answer the way both /api/chat and /api/generate do.
            const string json = "{\"message\":{\"role\":\"assistant\",\"content\":\"{\\\"edits\\\":[]}\"},"
                + "\"response\":\"{\\\"edits\\\":[]}\",\"done\":true}";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(Reply ?? json, Encoding.UTF8, "application/json")
            };
        }
    }

    private static async Task<object?> Complete(string baseUrl, OllamaStub stub, CollectingSink sink)
    {
        var contract = Seam.Type("IAiClient");
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Logging:Mode"] = "Debug",
                ["Ollama:BaseUrl"] = baseUrl,
                ["Ollama:Model"] = "test-model"
            })
            .Build();
        var services = new ServiceCollection().AddAppLogging(config, sink);
        // No request may ever leave the machine, whatever the registration does.
        services.ConfigureHttpClientDefaults(b => b.ConfigurePrimaryHttpMessageHandler(() => stub));
        Seam.AddAiClient(services, config);
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService(contract);
        return await Seam.Call(client, contract, "CompleteJsonAsync",
            "instruction-marker", "story-marker", "{\"type\":\"object\"}", CancellationToken.None);
    }

    // T29: the call goes to the local model and is logged as outbound, without prompt or body.
    [Fact]
    public async Task CompleteJsonAsync_LocalModel_ReturnsAnswerAndLogsOneOutboundCall()
    {
        var stub = new OllamaStub();
        var sink = new CollectingSink();

        var result = await Complete("http://localhost:11434", stub, sink);

        Assert.Equal(Answer, result);
        var (uri, body) = Assert.Single(stub.Requests);
        Assert.Equal(("localhost", 11434), (uri.Host, uri.Port));
        Assert.Contains("test-model", body);
        Assert.Contains("story-marker", body);
        var call = Assert.Single(sink.Events, e => e.Properties.TryGetValue("SourceContext", out var s)
            && s.ToString().Trim('"') == "AIBookstore.Outbound");
        Assert.Equal("http", ((ScalarValue)call.Properties["Kind"]).Value);
        Assert.Equal("http://localhost:11434", ((ScalarValue)call.Properties["Target"]).Value);
        var logged = string.Join("\n", sink.Events.Select(e =>
            e.RenderMessage() + string.Join(";", e.Properties.Values) + e.Exception));
        Assert.DoesNotContain("story-marker", logged);
        Assert.DoesNotContain("instruction-marker", logged);
    }

    // T30: story text never goes to another machine.
    [Theory]
    [InlineData("http://ai.example.com:11434")]
    [InlineData("http://localhost.example.com:11434")]
    public async Task CompleteJsonAsync_NonLocalUrl_IsRefusedAndSendsNothing(string baseUrl)
    {
        Seam.Type("IAiClient");
        var stub = new OllamaStub();

        var error = await Record.ExceptionAsync(() => Complete(baseUrl, stub, new CollectingSink()));

        Assert.NotNull(error);
        Assert.IsNotAssignableFrom<Xunit.Sdk.XunitException>(error);
        Assert.Empty(stub.Requests);
    }

    // A proxy or a half-started server can answer 200 with something else than Ollama's JSON.
    [Theory]
    [InlineData("<html>busy</html>")]
    [InlineData("[]")]
    [InlineData("{\"message\":\"busy\"}")]
    [InlineData("{\"message\":{\"content\":1}}")]
    public async Task CompleteJsonAsync_UnreadableReply_IsAnEmptyAnswer(string reply)
    {
        var stub = new OllamaStub { Reply = reply };

        var result = await Complete("http://localhost:11434", stub, new CollectingSink());

        Assert.Equal(string.Empty, result);
    }
}
