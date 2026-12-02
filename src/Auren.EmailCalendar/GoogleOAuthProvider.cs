using System.Text.Json;
using System.Text.Json.Serialization;

namespace Auren.EmailCalendar;

/// <summary>
/// Flot OAuth2 "authorization code" réel de Google (Gmail + Google
/// Calendar partagent le même endpoint de token). Pas de SDK Google
/// (NuGet bloqué dans l'environnement de développement) — endpoints REST documentés
/// publiquement, HttpClient + System.Text.Json suffisent, même approche
/// que <c>AnthropicCloudProvider</c>.
///
/// <c>access_type=offline</c> + <c>prompt=consent</c> sur l'URL
/// d'autorisation sont nécessaires pour obtenir un refresh token dès le
/// premier échange — sans ça Google n'en renvoie un qu'au tout premier
/// consentement de l'utilisateur, ce qui casserait silencieusement une
/// reconnexion.
/// </summary>
public sealed class GoogleOAuthProvider : IOAuthProvider
{
    private const string AuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";

    private readonly HttpClient _httpClient;

    public GoogleOAuthProvider(HttpClient httpClient) => _httpClient = httpClient;

    public EmailCalendarProviderKind Kind => EmailCalendarProviderKind.Google;

    public string BuildAuthorizationUrl(OAuthClientConfig config, string state)
    {
        var scope = string.Join(' ', config.Scopes);
        return $"{AuthorizationEndpoint}" +
            $"?client_id={Uri.EscapeDataString(config.ClientId ?? "")}" +
            $"&redirect_uri={Uri.EscapeDataString(config.RedirectUri)}" +
            $"&response_type=code" +
            $"&scope={Uri.EscapeDataString(scope)}" +
            $"&access_type=offline" +
            $"&prompt=consent" +
            $"&state={Uri.EscapeDataString(state)}";
    }

    public async Task<OAuthResult> ExchangeCodeAsync(OAuthClientConfig config, string authorizationCode, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(config.ClientId) || string.IsNullOrWhiteSpace(config.ClientSecret))
            return NotConfigured();

        var form = new Dictionary<string, string>
        {
            ["code"] = authorizationCode,
            ["client_id"] = config.ClientId,
            ["client_secret"] = config.ClientSecret,
            ["redirect_uri"] = config.RedirectUri,
            ["grant_type"] = "authorization_code"
        };
        return await PostTokenRequestAsync(form, previousRefreshToken: null, ct);
    }

    public async Task<OAuthResult> RefreshAsync(OAuthClientConfig config, string refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(config.ClientId) || string.IsNullOrWhiteSpace(config.ClientSecret))
            return NotConfigured();

        var form = new Dictionary<string, string>
        {
            ["refresh_token"] = refreshToken,
            ["client_id"] = config.ClientId,
            ["client_secret"] = config.ClientSecret,
            ["grant_type"] = "refresh_token"
        };
        // Google ne renvoie généralement pas de nouveau refresh_token sur
        // un refresh — on préserve l'actuel plutôt que de le perdre.
        return await PostTokenRequestAsync(form, previousRefreshToken: refreshToken, ct);
    }

    private async Task<OAuthResult> PostTokenRequestAsync(Dictionary<string, string> form, string? previousRefreshToken, CancellationToken ct)
    {
        try
        {
            using var content = new FormUrlEncodedContent(form);
            using var response = await _httpClient.PostAsync(TokenEndpoint, content, ct);
            var body = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
                return new OAuthResult { Success = false, Error = $"google_oauth_error: {TryExtractError(body) ?? $"HTTP {(int)response.StatusCode}"}" };

            var parsed = JsonSerializer.Deserialize<GoogleTokenResponse>(body);
            if (parsed is null || string.IsNullOrEmpty(parsed.AccessToken))
                return new OAuthResult { Success = false, Error = "google_oauth_error: malformed token response" };

            return new OAuthResult
            {
                Success = true,
                Tokens = new TokenSet
                {
                    AccessToken = parsed.AccessToken,
                    RefreshToken = parsed.RefreshToken ?? previousRefreshToken,
                    ExpiresAtUtc = DateTimeOffset.UtcNow.AddSeconds(parsed.ExpiresIn),
                    Scope = parsed.Scope ?? ""
                }
            };
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new OAuthResult { Success = false, Error = "timeout" };
        }
        catch (HttpRequestException ex)
        {
            return new OAuthResult { Success = false, Error = $"network_error: {ex.Message}" };
        }
    }

    private static OAuthResult NotConfigured() =>
        new() { Success = false, Error = "provider_not_configured: no Google OAuth client_id/client_secret available" };

    private static string? TryExtractError(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error_description", out var desc))
                return desc.GetString();
            if (doc.RootElement.TryGetProperty("error", out var err))
                return err.GetString();
        }
        catch (JsonException) { /* non-JSON error body, fall through */ }
        return null;
    }

    private sealed class GoogleTokenResponse
    {
        [JsonPropertyName("access_token")]
        public string? AccessToken { get; init; }
        [JsonPropertyName("refresh_token")]
        public string? RefreshToken { get; init; }
        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; init; }
        [JsonPropertyName("scope")]
        public string? Scope { get; init; }
    }
}
