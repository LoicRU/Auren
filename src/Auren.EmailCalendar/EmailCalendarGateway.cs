using Auren.Contracts;

namespace Auren.EmailCalendar;

/// <summary>
/// Capacités 119-130, point d'entrée unique pour lire/envoyer des emails
/// et lire/créer des événements de calendrier. Toujours : un jeton
/// valide via <see cref="EmailCalendarConnectionManager"/> (qui gère déjà
/// sa propre autorisation et son propre rafraîchissement) d'abord, puis
/// une autorisation Policy Engine supplémentaire spécifique à l'action
/// demandée (lire un inbox n'implique pas le droit d'envoyer un email),
/// puis l'appel réel au fournisseur, puis un reçu d'audit — même
/// structure que <c>FileGateway</c>.
///
/// Lectures en <see cref="RiskLevel.Medium"/>, écritures (envoyer un
/// email, créer un événement) en <see cref="RiskLevel.High"/> : même
/// convention que <c>FileGateway</c> et <c>SecretsVault</c>, pas une
/// échelle inventée pour ce module.
/// </summary>
public sealed class EmailCalendarGateway
{
    private readonly EmailCalendarConnectionManager _connections;
    private readonly Dictionary<EmailCalendarProviderKind, IEmailCalendarOperations> _operations;
    private readonly PolicyEngine _policy;
    private readonly AuditLog _auditLog;

    public EmailCalendarGateway(
        EmailCalendarConnectionManager connections,
        IEnumerable<IEmailCalendarOperations> operations,
        PolicyEngine policy, AuditLog auditLog)
    {
        _connections = connections;
        _operations = operations.ToDictionary(o => o.Kind);
        _policy = policy;
        _auditLog = auditLog;
    }

    public async Task<EmailListResult> ListInboxAsync(ProcessRole caller, EmailCalendarProviderKind kind, string accountLabel, int maxResults, string correlationId, CancellationToken ct)
    {
        var tokenResult = await _connections.GetValidAccessTokenAsync(caller, kind, accountLabel, correlationId, ct);
        if (!tokenResult.Success || tokenResult.AccessToken is null)
            return new EmailListResult { Success = false, Error = tokenResult.Error };

        var decision = Authorize(caller, kind, accountLabel, "list_inbox", RiskLevel.Medium, correlationId);
        if (!decision.Allowed)
            return new EmailListResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!_operations.TryGetValue(kind, out var ops))
            return new EmailListResult { Success = false, Error = $"provider_not_registered: {kind}" };

        var result = await ops.ListInboxAsync(tokenResult.AccessToken, maxResults, ct);
        _auditLog.AppendActionReceipt(correlationId, caller, Resource(kind, accountLabel), "list_inbox", result.Success, result.Success ? $"messages={result.Messages?.Count ?? 0}" : result.Error);
        return result;
    }

    public async Task<SendEmailResult> SendEmailAsync(ProcessRole caller, EmailCalendarProviderKind kind, string accountLabel, SendEmailRequest request, string correlationId, CancellationToken ct)
    {
        var tokenResult = await _connections.GetValidAccessTokenAsync(caller, kind, accountLabel, correlationId, ct);
        if (!tokenResult.Success || tokenResult.AccessToken is null)
            return new SendEmailResult { Success = false, Error = tokenResult.Error };

        var decision = Authorize(caller, kind, accountLabel, "send_email", RiskLevel.High, correlationId);
        if (!decision.Allowed)
            return new SendEmailResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!_operations.TryGetValue(kind, out var ops))
            return new SendEmailResult { Success = false, Error = $"provider_not_registered: {kind}" };

        var result = await ops.SendEmailAsync(tokenResult.AccessToken, request, ct);
        // Never logs the subject/body — same "what was said isn't this
        // system's business to record" rule ModelRequest.Prompt follows.
        _auditLog.AppendActionReceipt(correlationId, caller, Resource(kind, accountLabel), "send_email", result.Success, result.Success ? "sent" : result.Error);
        return result;
    }

    public async Task<CalendarEventListResult> ListUpcomingEventsAsync(ProcessRole caller, EmailCalendarProviderKind kind, string accountLabel, int maxResults, string correlationId, CancellationToken ct)
    {
        var tokenResult = await _connections.GetValidAccessTokenAsync(caller, kind, accountLabel, correlationId, ct);
        if (!tokenResult.Success || tokenResult.AccessToken is null)
            return new CalendarEventListResult { Success = false, Error = tokenResult.Error };

        var decision = Authorize(caller, kind, accountLabel, "list_events", RiskLevel.Medium, correlationId);
        if (!decision.Allowed)
            return new CalendarEventListResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!_operations.TryGetValue(kind, out var ops))
            return new CalendarEventListResult { Success = false, Error = $"provider_not_registered: {kind}" };

        var result = await ops.ListUpcomingEventsAsync(tokenResult.AccessToken, maxResults, ct);
        _auditLog.AppendActionReceipt(correlationId, caller, Resource(kind, accountLabel), "list_events", result.Success, result.Success ? $"events={result.Events?.Count ?? 0}" : result.Error);
        return result;
    }

    public async Task<CreateEventResult> CreateEventAsync(ProcessRole caller, EmailCalendarProviderKind kind, string accountLabel, CreateEventRequest request, string correlationId, CancellationToken ct)
    {
        var tokenResult = await _connections.GetValidAccessTokenAsync(caller, kind, accountLabel, correlationId, ct);
        if (!tokenResult.Success || tokenResult.AccessToken is null)
            return new CreateEventResult { Success = false, Error = tokenResult.Error };

        var decision = Authorize(caller, kind, accountLabel, "create_event", RiskLevel.High, correlationId);
        if (!decision.Allowed)
            return new CreateEventResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!_operations.TryGetValue(kind, out var ops))
            return new CreateEventResult { Success = false, Error = $"provider_not_registered: {kind}" };

        var result = await ops.CreateEventAsync(tokenResult.AccessToken, request, ct);
        _auditLog.AppendActionReceipt(correlationId, caller, Resource(kind, accountLabel), "create_event", result.Success, result.Success ? "created" : result.Error);
        return result;
    }

    private static string Resource(EmailCalendarProviderKind kind, string accountLabel) => $"emailcal:{kind}:{accountLabel}";

    private PolicyDecision Authorize(ProcessRole caller, EmailCalendarProviderKind kind, string accountLabel, string action, RiskLevel risk, string correlationId)
    {
        var resource = Resource(kind, accountLabel);
        var decision = _policy.Evaluate(new PolicyRequest { Subject = caller, Resource = resource, Action = action, Risk = risk, Category = FreezeCategory.Network }, correlationId);
        _auditLog.AppendPolicyDecision(correlationId, caller, resource, action, decision.Allowed, decision.Reason);
        return decision;
    }
}
