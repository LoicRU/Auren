namespace Auren.EmailCalendar;

/// <summary>
/// Capacités 119-130 ("Email / calendrier"). Un seul mécanisme OAuth2
/// (authorization code + refresh) derrière une interface commune
/// <see cref="IOAuthProvider"/>, avec une implémentation réelle par
/// fournisseur plutôt qu'un stub générique — Google et Microsoft ont des
/// endpoints et des formats de réponse différents, mais le même flot.
/// Ce fichier ne contient que les capacités d'authentification/stockage
/// de jeton ; lire/écrire des emails ou des événements de calendrier est
/// une couche ultérieure qui consommera <see cref="EmailCalendarConnectionManager.GetValidAccessTokenAsync"/>.
/// </summary>
public enum EmailCalendarProviderKind
{
    Google,
    Microsoft
}

/// <summary>Identifiants de l'app OAuth créée par l'utilisateur chez le
/// fournisseur (Google Cloud Console / portail Microsoft Entra) — jamais
/// inventés par ce code, jamais logués. Null/vide est traité comme
/// "non configuré" (même convention que <c>AnthropicCloudProvider</c>),
/// pas une exception.</summary>
public sealed record OAuthClientConfig
{
    public required string? ClientId { get; init; }
    public required string? ClientSecret { get; init; }
    public required string RedirectUri { get; init; }
    public required IReadOnlyList<string> Scopes { get; init; }
}

public sealed record TokenSet
{
    public required string AccessToken { get; init; }
    /// <summary>Null après un refresh Microsoft qui n'en renvoie pas de
    /// nouveau, ou si le consentement initial ne l'a jamais accordé
    /// (Google sans <c>access_type=offline</c>). Le jeton précédent doit
    /// alors être préservé par l'appelant plutôt qu'écrasé par null.</summary>
    public string? RefreshToken { get; init; }
    public required DateTimeOffset ExpiresAtUtc { get; init; }
    public required string Scope { get; init; }
}

public sealed record OAuthResult
{
    public required bool Success { get; init; }
    public TokenSet? Tokens { get; init; }
    public string? Error { get; init; }
}

/// <summary>Le contrat réel derrière chaque fournisseur. Pas de méthode
/// "revoke" côté fournisseur pour l'instant : déconnecter côté AUREN
/// (supprimer le jeton stocké) est déjà une révocation effective de ce
/// que l'app peut faire, et chaque fournisseur expose une révocation
/// serveur différente (endpoint dédié chez Google, aucun équivalent
/// direct chez Microsoft) — pas ajoutée tant qu'elle n'est pas
/// spécifiquement demandée.</summary>
public interface IOAuthProvider
{
    EmailCalendarProviderKind Kind { get; }

    /// <summary>Construit l'URL vers laquelle rediriger l'utilisateur —
    /// aucun appel réseau, c'est une simple construction de chaîne.</summary>
    string BuildAuthorizationUrl(OAuthClientConfig config, string state);

    Task<OAuthResult> ExchangeCodeAsync(OAuthClientConfig config, string authorizationCode, CancellationToken ct);

    /// <summary>Certains fournisseurs (Microsoft, et Google côté refresh)
    /// ne renvoient pas systématiquement un nouveau refresh token — voir
    /// <see cref="TokenSet.RefreshToken"/>.</summary>
    Task<OAuthResult> RefreshAsync(OAuthClientConfig config, string refreshToken, CancellationToken ct);
}
