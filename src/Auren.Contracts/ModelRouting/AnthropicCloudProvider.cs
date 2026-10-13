using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Auren.Contracts.ModelRouting;

/// <summary>
/// A real cloud provider — genuine HTTP calls to Anthropic's Messages
/// API (https://api.anthropic.com/v1/messages), no NuGet SDK needed
/// since the API is plain REST/JSON and HttpClient/System.Text.Json are
/// both in the BCL. One class, parameterized by model name, so the same
/// real logic backs both a fast/cheap tier and a premium tier — matching
/// the manual's "utiliser petit modèle... avant modèle premium".
///
/// The API key is read once at construction (never hardcoded, never
/// logged, never included in any exception message) and sent only in
/// the request header Anthropic's API expects. If no key is available,
/// this behaves exactly like <see cref="UnconfiguredCloudProvider"/> —
/// a clear, honest "not configured" failure, not a crash and not a
/// pretend success.
/// </summary>
public sealed class AnthropicCloudProvider : IModelProvider
{
    private const string ApiVersion = "2023-06-01";
    private readonly HttpClient _httpClient;
    private readonly string? _apiKey;
    private readonly string _modelName;
    private readonly int _maxTokens;

    /// <param name="httpClient">Injected for testability — production
    /// code should share one HttpClient instance across calls, not
    /// create one per request.</param>
    /// <param name="apiKey">Null/empty means "not configured" — handled
    /// as a clean failure, not an exception.</param>
    /// <param name="modelName">e.g. "claude-haiku-4-5-20251001" for the
    /// fast/cheap tier, "claude-opus-4-8" for the premium tier.</param>
    public AnthropicCloudProvider(HttpClient httpClient, string? apiKey, string modelName, int maxTokens = 1024)
    {
        _httpClient = httpClient;
        _apiKey = apiKey;
        _modelName = modelName;
        _maxTokens = maxTokens;
    }

    public async Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_apiKey))
        {
            return new ModelResponse
            {
                Success = false,
                Error = "provider_not_configured: no Anthropic API key available (set the ANTHROPIC_API_KEY environment variable)",
                ProviderUsed = _modelName
            };
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var messages = new List<AnthropicMessage> { new() { Role = "user", Content = request.Prompt } };
            var requestBody = new AnthropicRequest
            {
                Model = _modelName,
                MaxTokens = request.MaxOutputTokens ?? _maxTokens, // 061: real budget-driven ceiling when the caller provides one
                Messages = messages,
                // 058: a stable, rarely-changing system prompt is marked
                // cacheable via Anthropic's real cache_control field —
                // repeated calls sharing this prefix are cheaper and
                // faster on Anthropic's side, not a local cache this
                // codebase pretends to maintain itself.
                System = request.StableSystemPrompt is { } sp
                    ? [new AnthropicSystemBlock { Type = "text", Text = sp, CacheControl = new AnthropicCacheControl { Type = "ephemeral" } }]
                    : null
            };

            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages");
            httpRequest.Headers.Add("x-api-key", _apiKey);
            httpRequest.Headers.Add("anthropic-version", ApiVersion);
            httpRequest.Content = new StringContent(JsonSerializer.Serialize(requestBody, JsonOptions), Encoding.UTF8, "application/json");

            using var httpResponse = await _httpClient.SendAsync(httpRequest, ct);
            var responseBody = await httpResponse.Content.ReadAsStringAsync(ct);
            sw.Stop();

            if (!httpResponse.IsSuccessStatusCode)
            {
                // Anthropic's error responses are JSON with a message field;
                // surfaced without ever including the request prompt or the
                // API key in the error text.
                var errorDetail = TryExtractErrorMessage(responseBody) ?? $"HTTP {(int)httpResponse.StatusCode}";
                return new ModelResponse { Success = false, Error = $"anthropic_api_error: {errorDetail}", ProviderUsed = _modelName, Duration = sw.Elapsed };
            }

            var parsed = JsonSerializer.Deserialize<AnthropicResponse>(responseBody, JsonOptions);
            var text = parsed?.Content?.FirstOrDefault(c => c.Type == "text")?.Text;
            if (text is null)
                return new ModelResponse { Success = false, Error = "anthropic_api_error: response had no text content", ProviderUsed = _modelName, Duration = sw.Elapsed };

            return new ModelResponse
            {
                Success = true, Output = text, ProviderUsed = _modelName, Duration = sw.Elapsed,
                InputTokens = parsed?.Usage?.InputTokens, OutputTokens = parsed?.Usage?.OutputTokens,
                CacheReadInputTokens = parsed?.Usage?.CacheReadInputTokens,
                CacheCreationInputTokens = parsed?.Usage?.CacheCreationInputTokens
            };
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new ModelResponse { Success = false, Error = "timeout", ProviderUsed = _modelName, Duration = sw.Elapsed };
        }
        catch (HttpRequestException ex)
        {
            return new ModelResponse { Success = false, Error = $"network_error: {ex.Message}", ProviderUsed = _modelName, Duration = sw.Elapsed };
        }
    }

    private static string? TryExtractErrorMessage(string responseBody)
    {
        try
        {
            using var doc = JsonDocument.Parse(responseBody);
            if (doc.RootElement.TryGetProperty("error", out var errorElement) && errorElement.TryGetProperty("message", out var messageElement))
                return messageElement.GetString();
        }
        catch (JsonException) { /* non-JSON error body, fall through */ }
        return null;
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private sealed class AnthropicRequest
    {
        public required string Model { get; init; }
        public required int MaxTokens { get; init; }
        public required List<AnthropicMessage> Messages { get; init; }
        public List<AnthropicSystemBlock>? System { get; init; }
    }

    private sealed class AnthropicSystemBlock
    {
        public required string Type { get; init; }
        public required string Text { get; init; }
        [JsonPropertyName("cache_control")]
        public AnthropicCacheControl? CacheControl { get; init; }
    }

    private sealed class AnthropicCacheControl
    {
        public required string Type { get; init; }
    }

    private sealed class AnthropicMessage
    {
        public required string Role { get; init; }
        public required string Content { get; init; }
    }

    private sealed class AnthropicResponse
    {
        public List<AnthropicContentBlock>? Content { get; init; }
        public AnthropicUsage? Usage { get; init; }
    }

    private sealed class AnthropicUsage
    {
        public int InputTokens { get; init; }
        public int OutputTokens { get; init; }
        // Present whenever a request carries a cache_control block, per
        // Anthropic's Messages API — absent (null) on a plain, uncached
        // request. Real measured values, mapped through the same
        // snake_case naming policy as the two fields above.
        public int? CacheReadInputTokens { get; init; }
        public int? CacheCreationInputTokens { get; init; }
    }

    private sealed class AnthropicContentBlock
    {
        public string? Type { get; init; }
        public string? Text { get; init; }
    }
}
