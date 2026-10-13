using System.Text.Json;
using Auren.Contracts;
using Auren.Secrets;

namespace Auren.EmailCalendar;

public sealed record ConnectResult
{
    public required bool Success { get; init; }
    public string? AuthorizationUrl { get; init; }
    public string? Error { get; init; }
}

public sealed record AccessTokenResult
{
    public required bool Success { get; init; }
    public string? AccessToken { get; init; }
    public string? Error { get; init; }
}

/// <summary>
/// Capacités 119-130, couche authentification : orchestre le flot OAuth2
/// (démarrage → échange du code → stockage → rafraîchissement →
/// déconnexion) pour n'importe quel <see cref="IOAuthProvider"/>
/// enregistré, en passant systématiquement par le Policy Engine
/// (capacités 008-010) et le journal d'audit (011), et en stockant le
/// seul jeton — jamais client_id/secret, qui restent en configuration —
/// dans le coffre-fort de secrets existant (006/007) plutôt qu'un
/// mécanisme de stockage dédié.
///
/// Lire/envoyer des emails ou lire/créer des événements de calendrier
/// n'est PAS construit ici : ce gestionnaire s'arrête à "obtenir un
/// access token valide" (<see cref="GetValidAccessTokenAsync"/>), qui est
/// exactement ce qu'une future couche d'opérations Gmail/Graph API
/// consommera. Scindé volontairement : le scaffolding OAuth est
/// testable dès maintenant (mocks HTTP), les opérations réelles ne le
/// seront qu'une fois l'app OAuth de l'utilisateur créée chez chaque fournisseur.
/// </summary>
public sealed class EmailCalendarConnectionManager
{
    private readonly Dictionary<EmailCalendarProviderKind, IOAuthProvider> _providers;
    private readonly Dictionary<EmailCalendarProviderKind, OAuthClientConfig> _configs;
    private readonly SecretsVault _vault;
    private readonly PolicyEngine _policy;
    private readonly AuditLog _auditLog;
    private readonly StructuredLogger _logger;
    private readonly TimeSpan _refreshMargin;

    public EmailCalendarConnectionManager(
        IEnumerable<IOAuthProvider> providers,
        IReadOnlyDictionary<EmailCalendarProviderKind, OAuthClientConfig> configs,
        SecretsVault vault, PolicyEngine policy, AuditLog auditLog, StructuredLogger logger,
        TimeSpan? refreshMargin = null)
    {
        _providers = providers.ToDictionary(p => p.Kind);
        _configs = new Dictionary<EmailCalendarProviderKind, OAuthClientConfig>(configs);
        _vault = vault;
        _policy = policy;
        _auditLog = auditLog;
        _logger = logger;
        // Rafraîchir un peu avant l'expiration réelle évite qu'un appel
        // qui suit immédiatement GetValidAccessTokenAsync échoue parce
        // que le jeton a expiré entre les deux (latence réseau, horloge
        // légèrement désynchronisée côté fournisseur).
        _refreshMargin = refreshMargin ?? TimeSpan.FromMinutes(2);
    }

    private static string SecretName(EmailCalendarProviderKind kind, string accountLabel) => $"emailcal/{kind}/{accountLabel}/tokens";
    private static string Resource(EmailCalendarProviderKind kind, string accountLabel) => $"emailcal:{kind}:{accountLabel}";

    /// <summary>Étape 1 : construit l'URL d'autorisation à ouvrir dans un
    /// navigateur. Ne touche ni le réseau ni le coffre-fort — seule
    /// l'étape 2 (<see cref="CompleteConnectAsync"/>) le fait.</summary>
    public ConnectResult StartConnect(ProcessRole caller, EmailCalendarProviderKind kind, string accountLabel, string state, string correlationId)
    {
        var decision = Authorize(caller, kind, accountLabel, "connect", RiskLevel.Medium, correlationId);
        if (!decision.Allowed)
            return new ConnectResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!_providers.TryGetValue(kind, out var provider) || !_configs.TryGetValue(kind, out var config))
            return new ConnectResult { Success = false, Error = $"provider_not_registered: {kind}" };

        var url = provider.BuildAuthorizationUrl(config, state);
        _logger.Info($"OAuth connect started for {kind}/{accountLabel} by {caller}.", correlationId);
        _auditLog.AppendActionReceipt(correlationId, caller, Resource(kind, accountLabel), "connect_start", true, "authorization_url_issued");
        return new ConnectResult { Success = true, AuthorizationUrl = url };
    }

    /// <summary>Étape 2 : échange le code d'autorisation reçu sur
    /// <c>RedirectUri</c> contre un jeu de jetons, et le stocke dans le
    /// coffre-fort. Ré-autorisé indépendamment de l'étape 1 — un appelant
    /// qui a pu démarrer un flot OAuth n'a pas automatiquement le droit
    /// de compléter celui d'un autre.</summary>
    public async Task<ConnectResult> CompleteConnectAsync(ProcessRole caller, EmailCalendarProviderKind kind, string accountLabel, string authorizationCode, string correlationId, CancellationToken ct)
    {
        var decision = Authorize(caller, kind, accountLabel, "connect", RiskLevel.Medium, correlationId);
        if (!decision.Allowed)
            return new ConnectResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!_providers.TryGetValue(kind, out var provider) || !_configs.TryGetValue(kind, out var config))
            return new ConnectResult { Success = false, Error = $"provider_not_registered: {kind}" };

        var oauthResult = await provider.ExchangeCodeAsync(config, authorizationCode, ct);
        if (!oauthResult.Success || oauthResult.Tokens is null)
        {
            _auditLog.AppendActionReceipt(correlationId, caller, Resource(kind, accountLabel), "connect", false, oauthResult.Error ?? "exchange_failed");
            return new ConnectResult { Success = false, Error = oauthResult.Error ?? "exchange_failed" };
        }

        var stored = StoreTokens(caller, kind, accountLabel, oauthResult.Tokens, correlationId);
        if (!stored.Success)
        {
            _auditLog.AppendActionReceipt(correlationId, caller, Resource(kind, accountLabel), "connect", false, stored.Error ?? "token_store_failed");
            return new ConnectResult { Success = false, Error = stored.Error };
        }

        _logger.Info($"OAuth connect completed for {kind}/{accountLabel} by {caller}.", correlationId);
        _auditLog.AppendActionReceipt(correlationId, caller, Resource(kind, accountLabel), "connect", true, "connected");
        return new ConnectResult { Success = true };
    }

    /// <summary>Le point d'entrée qu'une future couche de lecture/écriture
    /// email/calendrier appellera avant chaque appel API réel. Rafraîchit
    /// automatiquement et de façon transparente un jeton proche de
    /// l'expiration ; ne cache jamais un échec de rafraîchissement
    /// derrière un jeton expiré silencieusement retourné comme valide.</summary>
    public async Task<AccessTokenResult> GetValidAccessTokenAsync(ProcessRole caller, EmailCalendarProviderKind kind, string accountLabel, string correlationId, CancellationToken ct)
    {
        var decision = Authorize(caller, kind, accountLabel, "read", RiskLevel.Low, correlationId);
        if (!decision.Allowed)
            return new AccessTokenResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        var name = SecretName(kind, accountLabel);
        var secret = _vault.Get(caller, name, correlationId);
        if (!secret.Success || secret.Value is null)
            return new AccessTokenResult { Success = false, Error = secret.Error ?? "not_connected" };

        var tokens = JsonSerializer.Deserialize<TokenSet>(secret.Value);
        if (tokens is null)
            return new AccessTokenResult { Success = false, Error = "corrupt_token_record" };

        if (DateTimeOffset.UtcNow + _refreshMargin < tokens.ExpiresAtUtc)
            return new AccessTokenResult { Success = true, AccessToken = tokens.AccessToken };

        if (tokens.RefreshToken is null)
            return new AccessTokenResult { Success = false, Error = "expired_no_refresh_token" };

        if (!_providers.TryGetValue(kind, out var provider) || !_configs.TryGetValue(kind, out var config))
            return new AccessTokenResult { Success = false, Error = $"provider_not_registered: {kind}" };

        var refreshDecision = Authorize(caller, kind, accountLabel, "refresh", RiskLevel.Medium, correlationId);
        if (!refreshDecision.Allowed)
            return new AccessTokenResult { Success = false, Error = $"policy_denied: {refreshDecision.Reason}" };

        var refreshed = await provider.RefreshAsync(config, tokens.RefreshToken, ct);
        if (!refreshed.Success || refreshed.Tokens is null)
        {
            _auditLog.AppendActionReceipt(correlationId, caller, Resource(kind, accountLabel), "refresh", false, refreshed.Error ?? "refresh_failed");
            return new AccessTokenResult { Success = false, Error = refreshed.Error ?? "refresh_failed" };
        }

        var stored = StoreTokens(caller, kind, accountLabel, refreshed.Tokens, correlationId);
        if (!stored.Success)
        {
            _auditLog.AppendActionReceipt(correlationId, caller, Resource(kind, accountLabel), "refresh", false, stored.Error ?? "token_store_failed");
            return new AccessTokenResult { Success = false, Error = stored.Error };
        }

        _auditLog.AppendActionReceipt(correlationId, caller, Resource(kind, accountLabel), "refresh", true, "refreshed");
        return new AccessTokenResult { Success = true, AccessToken = refreshed.Tokens.AccessToken };
    }

    /// <summary>Supprime le jeton stocké. Volontairement de risque High :
    /// plus sensible qu'une simple lecture, au même titre qu'une
    /// suppression de secret dans <c>SecretsVault</c> directement.</summary>
    public SecretAccessResult Disconnect(ProcessRole caller, EmailCalendarProviderKind kind, string accountLabel, string correlationId)
    {
        var decision = Authorize(caller, kind, accountLabel, "disconnect", RiskLevel.High, correlationId);
        if (!decision.Allowed)
            return new SecretAccessResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        var result = _vault.Delete(caller, SecretName(kind, accountLabel), correlationId);
        _logger.Info($"OAuth disconnect for {kind}/{accountLabel} by {caller}: {(result.Success ? "removed" : result.Error)}.", correlationId);
        _auditLog.AppendActionReceipt(correlationId, caller, Resource(kind, accountLabel), "disconnect", result.Success, result.Success ? "disconnected" : result.Error ?? "unknown_error");
        return result;
    }

    private SecretAccessResult StoreTokens(ProcessRole caller, EmailCalendarProviderKind kind, string accountLabel, TokenSet tokens, string correlationId) =>
        _vault.Set(caller, SecretName(kind, accountLabel), JsonSerializer.Serialize(tokens), correlationId);

    /// <summary>Every action here is a real call to a third-party cloud
    /// (Google/Microsoft) or a credential tied to one — tagged with the
    /// <see cref="FreezeCategory.Network"/> category so <see cref="EmergencyFreeze"/>'s
    /// zero-cloud mode structurally blocks it too, the same invariant
    /// <c>ModelRouter</c> relies on for cloud model providers. Never
    /// remove this tag to "simplify" the call.</summary>
    private PolicyDecision Authorize(ProcessRole caller, EmailCalendarProviderKind kind, string accountLabel, string action, RiskLevel risk, string correlationId)
    {
        var resource = Resource(kind, accountLabel);
        var decision = _policy.Evaluate(new PolicyRequest { Subject = caller, Resource = resource, Action = action, Risk = risk, Category = FreezeCategory.Network }, correlationId);
        _auditLog.AppendPolicyDecision(correlationId, caller, resource, action, decision.Allowed, decision.Reason);
        return decision;
    }
}
