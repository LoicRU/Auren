using System.Text.Json;
using System.Text.Json.Serialization;

namespace Auren.EmailCalendar;

/// <summary>
/// Flot OAuth2 "authorization code" réel de la plateforme d'identité
/// Microsoft (v2.0 endpoint), partagé par Outlook Mail et Outlook
/// Calendar via Microsoft Graph. Tenant "common" en dur : c'est le choix
/// correct pour une app qui doit accepter à la fois des comptes
/// professionnels/scolaires et des comptes Microsoft personnels — le cas
/// par défaut pour un assistant personnel comme AUREN. Mêmes contraintes
/// que <see cref="GoogleOAuthProvider"/> : pas de SDK, endpoints REST
/// documentés publiquement.
/// </summary>
public sealed class MicrosoftOAuthProvider : IOAuthProvider
{
    private const string AuthorizationEndpoint = "https://login.microsoftonline.com/common/oauth2/v2.0/authorize";
    private const string TokenEndpoint = "https://login.microsoftonline.com/common/oauth2/v2.0/token";

    private readonly HttpClient _httpClient;

    public MicrosoftOAuthProvider(HttpClient httpClient) => _httpClient = httpClient;

    public EmailCalendarProviderKind Kind => EmailCalendarProviderKind.Microsoft;

    public string BuildAuthorizationUrl(OAuthClientConfig config, string state)
    {
        var scope = string.Join(' ', config.Scopes);
        return $"{AuthorizationEndpoint}" +
            $"?client_id={Uri.EscapeDataString(config.ClientId ?? "")}" +
            $"&redirect_uri={Uri.EscapeDataString(config.RedirectUri)}" +
            $"&response_type=code" +
            $"&response_mode=query" +
            $"&scope={Uri.EscapeDataString(scope)}" +
            $"&state={Uri.EscapeDataString(state)}";
    }

    public async Task<OAuthResult> ExchangeCodeAsync(OAuthClientConfig config, string authorizationCode, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(config.ClientId) || string.IsNullOrWhiteSpace(config.ClientSecret))
            return NotConfigured();

        var form = new Dictionary<string, string>
        {
            ["client_id"] = config.ClientId,
            ["client_secret"] = config.ClientSecret,
            ["code"] = authorizationCode,
            ["redirect_uri"] = config.RedirectUri,
            ["grant_type"] = "authorization_code",
            ["scope"] = string.Join(' ', config.Scopes)
        };
        return await PostTokenRequestAsync(form, previousRefreshToken: null, ct);
    }

    public async Task<OAuthResult> RefreshAsync(OAuthClientConfig config, string refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(config.ClientId) || string.IsNullOrWhiteSpace(config.ClientSecret))
            return NotConfigured();

        var form = new Dictionary<string, string>
        {
            ["client_id"] = config.ClientId,
            ["client_secret"] = config.ClientSecret,
            ["refresh_token"] = refreshToken,
            ["grant_type"] = "refresh_token",
            ["scope"] = string.Join(' ', config.Scopes)
        };
        // Microsoft renvoie en général un nouveau refresh_token (rotation
        // systématique) ; on garde l'ancien seulement si absent de la
        // réponse, par cohérence avec GoogleOAuthProvider.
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
                return new OAuthResult { Success = false, Error = $"microsoft_oauth_error: {TryExtractError(body) ?? $"HTTP {(int)response.StatusCode}"}" };

            var parsed = JsonSerializer.Deserialize<MicrosoftTokenResponse>(body);
            if (parsed is null || string.IsNullOrEmpty(parsed.AccessToken))
                return new OAuthResult { Success = false, Error = "microsoft_oauth_error: malformed token response" };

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
        new() { Success = false, Error = "provider_not_configured: no Microsoft OAuth client_id/client_secret available" };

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

    private sealed class MicrosoftTokenResponse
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
