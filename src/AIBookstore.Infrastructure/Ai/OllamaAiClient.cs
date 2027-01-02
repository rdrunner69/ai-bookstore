using System.Net.Http.Json;
using System.Text.Json;
using AIBookstore.Application.Stories;

namespace AIBookstore.Infrastructure.Ai;

// Local Ollama. Prompt, story text and answer are never logged.
public sealed class OllamaAiClient : IAiClient
{
    private readonly HttpClient _http;
    private readonly string _model;

    private readonly int _contextSize;

    public OllamaAiClient(HttpClient http, string model, int contextSize = 16384)
    {
        _http = http;
        _model = model;
        _contextSize = contextSize;
    }

    public Task<string> CompleteJsonAsync(
        string instruction, string data, string schema, CancellationToken ct = default)
        => CompleteJsonAtAsync(instruction, data, schema, 0, ct);

    public async Task<string> CompleteJsonAtAsync(
        string instruction, string data, string schema, double temperature, CancellationToken ct = default)
    {
        // Written this way round so that NaN is refused too.
        if (!(temperature >= 0 && temperature <= 2))
        {
            throw new ArgumentOutOfRangeException(nameof(temperature), "Temperature is 0 to 2.");
        }

        using var format = JsonDocument.Parse(schema);
        var request = new
        {
            model = _model,
            messages = new[]
            {
                new { role = "system", content = instruction },
                new { role = "user", content = data }
            },
            format = format.RootElement,
            stream = false,
            think = false,
            // A looping answer ends here and is refused, instead of running into the timeout.
            options = new { temperature, num_ctx = _contextSize, num_predict = _contextSize / 2 }
        };

        using var response = await _http.PostAsJsonAsync("api/chat", request, ct);
        response.EnsureSuccessStatusCode();
        return Content(await response.Content.ReadAsStringAsync(ct));
    }

    // A reply that cannot be read is an empty answer, which the caller refuses like any bad one.
    private static string Content(string reply)
    {
        try
        {
            using var json = JsonDocument.Parse(reply);
            return json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("message", out var message)
                && message.ValueKind == JsonValueKind.Object
                && message.TryGetProperty("content", out var content)
                && content.ValueKind == JsonValueKind.String
                    ? content.GetString()!
                    : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }
}
