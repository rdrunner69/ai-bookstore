using System.Net;
using System.Text.Json;
using AIBookstore.Application.Stories;
using AIBookstore.Infrastructure.Ai;

namespace AIBookstore.Infrastructure.Tests;

/// <summary>#90: the Anthropic API behind IAiClient. The HTTP handler is a fake; nothing leaves the machine.</summary>
public sealed class AnthropicAiClientTests
{
    private const string Key = "test-key-not-real";
    private const string Schema = """{"type":"object","properties":{"a":{"type":"integer"}}}""";
    private const string Accepted =
        """{"stop_reason":"end_turn","content":[{"type":"thinking","thinking":""},{"type":"text","text":"{\"a\":1}"}]}""";

    private sealed class FakeHandler : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Sent { get; } = [];
        public Queue<HttpResponseMessage> Replies { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Sent.Add((request, await request.Content!.ReadAsStringAsync(ct)));
            return Replies.Count > 0 ? Replies.Dequeue() : Reply(HttpStatusCode.OK, Accepted);
        }
    }

    private readonly FakeHandler _handler = new();
    private readonly List<TimeSpan> _waits = [];

    private static HttpResponseMessage Reply(HttpStatusCode status, string body, int? retryAfter = null)
    {
        var reply = new HttpResponseMessage(status) { Content = new StringContent(body) };
        if (retryAfter is { } seconds)
        {
            reply.Headers.Add("retry-after", seconds.ToString());
        }

        return reply;
    }

    private static HttpResponseMessage Limited(int? retryAfter = null) => Reply(
        HttpStatusCode.TooManyRequests, """{"error":{"type":"rate_limit_error","message":"slow down"}}""", retryAfter);

    private Task<string> Complete(string schema = Schema) =>
        new AnthropicAiClient(new HttpClient(_handler), Key, "claude-sonnet-5-6", (wait, _) =>
        {
            _waits.Add(wait);
            return Task.CompletedTask;
        }).CompleteJsonAsync("Write {name}.", """{"genre":"g"}""", schema);

    private JsonElement SentSchema() => JsonDocument.Parse(Assert.Single(_handler.Sent).Body).RootElement
        .GetProperty("output_config").GetProperty("format").GetProperty("schema");

    [Fact]
    public async Task CompleteJsonAsync_Success_ReturnsTheTextBlock()
    {
        Assert.Equal("""{"a":1}""", await Complete());
    }

    [Fact]
    public async Task CompleteJsonAsync_AnyCall_PostsToTheFixedHostWithoutSamplingParameters()
    {
        await Complete();

        var (request, body) = Assert.Single(_handler.Sent);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.anthropic.com/v1/messages", request.RequestUri!.AbsoluteUri);
        Assert.Equal(Key, Assert.Single(request.Headers.GetValues("x-api-key")));
        Assert.Equal("2026-10-21", Assert.Single(request.Headers.GetValues("anthropic-version")));
        var sent = JsonDocument.Parse(body).RootElement;
        Assert.Equal(
            ["model", "max_tokens", "system", "messages", "output_config"],
            sent.EnumerateObject().Select(p => p.Name));
        Assert.Equal("claude-sonnet-5-6", sent.GetProperty("model").GetString());
        Assert.Equal("Write {name}.", sent.GetProperty("system").GetString());
        Assert.Equal("""{"genre":"g"}""", sent.GetProperty("messages")[0].GetProperty("content").GetString());
        Assert.Equal("json_schema", sent.GetProperty("output_config").GetProperty("format").GetProperty("type").GetString());
        Assert.DoesNotContain(Key, body);
    }

    [Fact]
    public async Task CompleteJsonAsync_Schema_IsMadeStrict()
    {
        await Complete("""
            {"type":"object","properties":{
              "none":{"type":"array","items":{"type":"string"},"maxItems":0},
              "some":{"type":"array","minItems":3,"items":{"type":"object","properties":{"n":{"type":"integer","minimum":1}}}},
              "owner":{"type":["string","null"],"enum":["a",null]},
              "place":{"type":["string","null"]}}}
            """);

        var schema = SentSchema();
        var properties = schema.GetProperty("properties");
        Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
        Assert.False(properties.GetProperty("some").GetProperty("items").GetProperty("additionalProperties").GetBoolean());
        var raw = schema.GetRawText();
        Assert.DoesNotContain("maxItems", raw);
        Assert.DoesNotContain("minItems", raw);
        Assert.DoesNotContain("minimum", raw);
        Assert.Equal("Must be an empty array.", properties.GetProperty("none").GetProperty("description").GetString());
        Assert.Equal(
            """{"anyOf":[{"type":"string","enum":["a"]},{"type":"null"}]}""",
            properties.GetProperty("owner").GetRawText());
        Assert.Equal("""{"type":["string","null"]}""", properties.GetProperty("place").GetRawText());
    }

    [Theory]
    [InlineData("max_tokens")]
    [InlineData("refusal")]
    public async Task CompleteJsonAsync_UnfinishedAnswer_ThrowsAfterOneRequest(string reason)
    {
        _handler.Replies.Enqueue(Reply(HttpStatusCode.OK,
            $$"""{"stop_reason":"{{reason}}","content":[{"type":"text","text":"{"}]}"""));

        var failed = await Assert.ThrowsAsync<AiProviderException>(() => Complete());

        Assert.Equal(AiProviderError.Failed, failed.Reason);
        Assert.Contains(reason, failed.Message);
        Assert.Single(_handler.Sent);
    }

    [Theory]
    [InlineData(401, AiProviderError.KeyRejected)]
    [InlineData(403, AiProviderError.KeyRejected)]
    [InlineData(402, AiProviderError.UsageLimit)]
    [InlineData(400, AiProviderError.Failed)]
    [InlineData(500, AiProviderError.Failed)]
    [InlineData(302, AiProviderError.Failed)]
    public async Task CompleteJsonAsync_ErrorStatus_ThrowsWithoutRetry(int status, AiProviderError expected)
    {
        _handler.Replies.Enqueue(Reply((HttpStatusCode)status, """{"error":{"message":"no"}}"""));

        var failed = await Assert.ThrowsAsync<AiProviderException>(() => Complete());

        Assert.Equal(expected, failed.Reason);
        Assert.DoesNotContain(Key, failed.Message);
        Assert.Single(_handler.Sent);
    }

    [Fact]
    public async Task CompleteJsonAsync_RateLimitedOnce_WaitsRetryAfterAndSucceeds()
    {
        _handler.Replies.Enqueue(Limited(retryAfter: 7));

        Assert.Equal("""{"a":1}""", await Complete());

        Assert.Equal([TimeSpan.FromSeconds(7)], _waits);
        Assert.Equal(2, _handler.Sent.Count);
    }

    [Fact]
    public async Task CompleteJsonAsync_KeepsBeingLimited_StopsAfterTwoRetries()
    {
        for (var i = 0; i < 3; i++)
        {
            _handler.Replies.Enqueue(Limited());
        }

        var failed = await Assert.ThrowsAsync<AiProviderException>(() => Complete());

        Assert.Equal(AiProviderError.UsageLimit, failed.Reason);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)], _waits);
        Assert.Equal(3, _handler.Sent.Count);
    }

    [Fact]
    public async Task CompleteJsonAsync_RetryAfterTooLong_StopsAtOnce()
    {
        _handler.Replies.Enqueue(Limited(retryAfter: 3600));

        var failed = await Assert.ThrowsAsync<AiProviderException>(() => Complete());

        Assert.Equal(AiProviderError.UsageLimit, failed.Reason);
        Assert.Empty(_waits);
        Assert.Single(_handler.Sent);
    }

    [Fact]
    public async Task CompleteJsonAsync_SpendLimit_StopsAtOnce()
    {
        _handler.Replies.Enqueue(Reply(HttpStatusCode.TooManyRequests,
            """{"error":{"message":"limit","details":{"error_code":"enforced_spend_limit_reached"}}}"""));

        await Assert.ThrowsAsync<AiProviderException>(() => Complete());

        Assert.Empty(_waits);
        Assert.Single(_handler.Sent);
    }

    [Fact]
    public void CreateHandler_Redirects_AreNotFollowed()
    {
        Assert.False(AnthropicAiClient.CreateHandler().AllowAutoRedirect);
    }
}
