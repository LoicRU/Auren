using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Auren.Contracts.ModelRouting;

/// <summary>
/// A real local provider — genuine HTTP calls to Ollama's local REST API
/// (http://localhost:11434 by default), which runs an actual model on
/// the machine it's installed on, no cloud round-trip. This is the
/// honest way to build capability 063's "petit modèle/logique locale"
/// tier: not a fake local model (that would misrepresent what's
/// happening), and not something this Linux dev environment can run either — it has
/// no GPU, no downloaded model weights, and no Ollama installation. The
/// code is real and complete; running it for real requires Ollama
/// installed on whoever's machine calls it, which in practice means the
/// user's own computer, not this development environment.
/// </summary>
public sealed class OllamaProvider : IModelProvider
{
    private readonly HttpClient _httpClient;
    private readonly string _baseUrl;
    private readonly string _modelName;

    public OllamaProvider(HttpClient httpClient, string modelName, string baseUrl = "http://localhost:11434")
    {
        _httpClient = httpClient;
        _modelName = modelName;
        _baseUrl = baseUrl.TrimEnd('/');
    }

    /// <summary>Returns an unsuccessful response with ollama_cancelled when the caller cancels,
    /// timeout when the HTTP client times out, or ollama_unreachable on connection failure.</summary>
    public async Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            // Ollama's API has no separate "system" concept this client
            // uses, and no prompt-caching equivalent — so a caller's
            // StableSystemPrompt (e.g. HierarchicalSummarizer's fixed
            // instruction text, split out so Anthropic can cache it) is
            // still honored here, just reassembled into one prompt rather
            // than dropped. Dropping it silently would have been a real
            // regression the day anything routed a StableSystemPrompt
            // request to the free/local tier that Cost-priority routing
            // naturally prefers.
            var effectivePrompt = request.StableSystemPrompt is { } sp ? $"{sp}\n\n{request.Prompt}" : request.Prompt;
            var requestBody = new OllamaRequest { Model = _modelName, Prompt = effectivePrompt, Stream = false };

            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/api/generate")
            {
                Content = new StringContent(JsonSerializer.Serialize(requestBody, JsonOptions), Encoding.UTF8, "application/json")
            };

            using var httpResponse = await _httpClient.SendAsync(httpRequest, ct);
            var responseBody = await httpResponse.Content.ReadAsStringAsync(ct);
            sw.Stop();

            if (!httpResponse.IsSuccessStatusCode)
                return new ModelResponse { Success = false, Error = $"ollama_error: HTTP {(int)httpResponse.StatusCode}", ProviderUsed = _modelName, Duration = sw.Elapsed };

            var parsed = JsonSerializer.Deserialize<OllamaResponse>(responseBody, JsonOptions);
            if (parsed?.Response is null)
                return new ModelResponse { Success = false, Error = "ollama_error: response had no text content", ProviderUsed = _modelName, Duration = sw.Elapsed };

            return new ModelResponse { Success = true, Output = parsed.Response, ProviderUsed = _modelName, Duration = sw.Elapsed };
        }
        catch (OperationCanceledException)
        {
            var error = ct.IsCancellationRequested ? "ollama_cancelled" : "timeout";
            return new ModelResponse { Success = false, Error = error, ProviderUsed = _modelName, Duration = sw.Elapsed };
        }
        catch (HttpRequestException ex)
        {
            // The single most common real failure for this provider:
            // Ollama isn't running locally. A clear, specific message
            // rather than a generic network error.
            return new ModelResponse
            {
                Success = false,
                Error = $"ollama_unreachable: could not connect to {_baseUrl} — is Ollama running? ({ex.Message})",
                ProviderUsed = _modelName,
                Duration = sw.Elapsed
            };
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private sealed class OllamaRequest
    {
        public required string Model { get; init; }
        public required string Prompt { get; init; }
        public required bool Stream { get; init; }
    }

    private sealed class OllamaResponse
    {
        public string? Response { get; init; }
    }
}
