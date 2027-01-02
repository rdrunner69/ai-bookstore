using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AIBookstore.Application.Stories;

namespace AIBookstore.Infrastructure.Ai;

// The Anthropic Messages API, paid per token. Nothing here is logged: not the key, prompt or answer.
public sealed class AnthropicAiClient : IAiClient
{
    // Fixed, so that no setting can send the key or a story anywhere else.
    private static readonly Uri Endpoint = new("https://api.anthropic.com/v1/messages");

    private const string ApiVersion = "2026-10-21";
    private const int MaxRetries = 2;

    // A longer wait is left to the person, who can resume the draft later.
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(60);

    private readonly HttpClient _http;
    private readonly string _apiKey;
    private readonly string _model;
    private readonly int _maxTokens;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public AnthropicAiClient(
        HttpClient http, string apiKey, string model, Func<TimeSpan, CancellationToken, Task>? delay = null,
        int maxTokens = 16000)
    {
        _http = http;
        _apiKey = apiKey;
        _model = model;
        _delay = delay ?? Task.Delay;
        _maxTokens = maxTokens;
    }

    // A redirect would carry the key to another address.
    public static SocketsHttpHandler CreateHandler() => new() { AllowAutoRedirect = false };

    // The models this is for refuse sampling parameters.
    public bool AcceptsTemperature => false;

    public async Task<string> CompleteJsonAsync(
        string instruction, string data, string schema, CancellationToken ct = default)
    {
        var body = new
        {
            model = _model,
            max_tokens = _maxTokens,
            system = instruction,
            messages = new[] { new { role = "user", content = data } },
            output_config = new { format = new { type = "json_schema", schema = Strict(schema) } }
        };

        for (var retry = 0; ; retry++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint) { Content = JsonContent.Create(body) };
            request.Headers.Add("x-api-key", _apiKey);
            request.Headers.Add("anthropic-version", ApiVersion);
            using var response = await _http.SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (response.IsSuccessStatusCode)
            {
                return Answer(text);
            }

            if (retry < MaxRetries && Wait(response, text, retry) is { } wait)
            {
                await _delay(wait, ct);
                continue;
            }

            throw Failure(response.StatusCode, text);
        }
    }

    // Only for a rate limit or an overload that a short wait can clear; otherwise null.
    private static TimeSpan? Wait(HttpResponseMessage response, string body, int retry)
    {
        if ((int)response.StatusCode is not (429 or 529)
            || body.Contains("enforced_spend_limit_reached", StringComparison.Ordinal)
            || (response.Headers.TryGetValues("x-should-retry", out var should) && should.Contains("false")))
        {
            return null;
        }

        var after = response.Headers.RetryAfter;
        var wait = after?.Delta ?? (after?.Date - DateTimeOffset.UtcNow) ?? TimeSpan.FromSeconds(2 << retry);
        return wait > LongestWait ? null : wait < TimeSpan.Zero ? TimeSpan.Zero : wait;
    }

    private static string Answer(string body)
    {
        using var reply = Parse(body);
        if (reply?.RootElement is { ValueKind: JsonValueKind.Object } root)
        {
            var stop = Text(root, "stop_reason");
            if (stop != "end_turn")
            {
                throw new AiProviderException(AiProviderError.Failed,
                    $"Claude did not finish the answer (stop reason: {OneLine(stop ?? "none")}).");
            }

            // Thinking blocks may come first.
            if (root.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
            {
                var answer = string.Concat(content.EnumerateArray()
                    .Where(block => Text(block, "type") == "text")
                    .Select(block => Text(block, "text")));
                if (answer.Length > 0)
                {
                    return answer;
                }
            }
        }

        throw new AiProviderException(AiProviderError.Failed, "The Anthropic API sent an unreadable answer.");
    }

    private AiProviderException Failure(HttpStatusCode status, string body)
    {
        using var reply = Parse(body);
        var said = reply?.RootElement is { ValueKind: JsonValueKind.Object } root
            && root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object
                ? Text(error, "message")
                : null;
        var detail = $"HTTP {(int)status}"
            + (said is null ? "" : $": {OneLine(said.Replace(_apiKey, "***"))}");

        return (int)status switch
        {
            401 or 403 => new(AiProviderError.KeyRejected, $"The Anthropic API refused the key. {detail}"),
            402 or 429 => new(AiProviderError.UsageLimit,
                $"Anthropic usage or billing limit reached; resume later. {detail}"),
            _ => new(AiProviderError.Failed, $"The Anthropic API failed. {detail}")
        };
    }

    // The API takes a subset of JSON Schema. What is dropped here is still checked by the callers.
    private static JsonNode Strict(string schema)
    {
        var root = JsonNode.Parse(schema)!;
        Adapt(root);
        return root;
    }

    private static void Adapt(JsonNode? node)
    {
        if (node is not JsonObject schema)
        {
            return;
        }

        if (schema["maxItems"]?.GetValue<int>() == 0)
        {
            schema["description"] = "Must be an empty array.";
        }

        foreach (var unsupported in (string[])["maxItems", "minimum", "maximum", "multipleOf"])
        {
            schema.Remove(unsupported);
        }

        if (schema["minItems"]?.GetValue<int>() > 1)
        {
            schema.Remove("minItems");
        }

        if (schema["properties"] is JsonObject properties)
        {
            foreach (var property in properties.ToList())
            {
                Adapt(property.Value);
            }

            schema["additionalProperties"] = false;
        }

        Adapt(schema["items"]);
        NullableEnum(schema);
    }

    // A type list beside an enum is written as two alternatives.
    private static void NullableEnum(JsonObject schema)
    {
        if (schema["type"] is not JsonArray types || schema["enum"] is not JsonArray allowed)
        {
            return;
        }

        var type = types.Select(t => t!.GetValue<string>()).First(t => t != "null");
        var values = new JsonArray(allowed.Where(v => v is not null).Select(v => v!.DeepClone()).ToArray());
        schema.Remove("type");
        schema.Remove("enum");
        schema["anyOf"] = new JsonArray(
            new JsonObject { ["type"] = type, ["enum"] = values },
            new JsonObject { ["type"] = "null" });
    }

    private static JsonDocument? Parse(string body)
    {
        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    // For the console: one line, no control characters, not long.
    private static string OneLine(string text)
    {
        var line = string.Concat(
            string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                .Where(c => !char.IsControl(c)));
        return line.Length <= 200 ? line : line[..200];
    }
}
