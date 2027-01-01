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

    public async Task<string> CompleteJsonAsync(
        string instruction, string data, string schema, CancellationToken ct = default)
    {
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
            options = new { temperature = 0, num_ctx = _contextSize, num_predict = _contextSize / 2 }
        };

        using var response = await _http.PostAsJsonAsync("api/chat", request, ct);
        response.EnsureSuccessStatusCode();
        using var answer = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));

        return answer.RootElement.TryGetProperty("message", out var message)
            && message.TryGetProperty("content", out var content)
                ? content.GetString() ?? string.Empty
                : string.Empty;
    }
}
