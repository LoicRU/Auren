namespace Auren.EmailCalendar;

/// <summary>
/// Capacités 119-130, couche opérations : lire/lister des emails, en
/// envoyer, lire/créer des événements de calendrier. Consomme un access
/// token déjà valide (obtenu via <see cref="EmailCalendarConnectionManager"/>)
/// plutôt que de gérer l'authentification elle-même — même séparation
/// que <c>FileGateway</c> (politique) vs <c>FileScopePolicy</c> (portée).
/// </summary>
public sealed record EmailSummary
{
    public required string Id { get; init; }
    public required string Subject { get; init; }
    public required string From { get; init; }
    public required string Snippet { get; init; }
    public required DateTimeOffset ReceivedUtc { get; init; }
}

public sealed record EmailListResult
{
    public required bool Success { get; init; }
    public IReadOnlyList<EmailSummary>? Messages { get; init; }
    public string? Error { get; init; }
}

public sealed record SendEmailRequest
{
    public required string To { get; init; }
    public required string Subject { get; init; }
    public required string Body { get; init; }
}

public sealed record SendEmailResult
{
    public required bool Success { get; init; }
    /// <summary>Null pour Microsoft : l'endpoint Graph <c>sendMail</c> ne
    /// renvoie rien (202 Accepted, corps vide) — ce n'est pas un échec de
    /// parsing, c'est le comportement documenté de l'API.</summary>
    public string? MessageId { get; init; }
    public string? Error { get; init; }
}

public sealed record CalendarEventSummary
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required DateTimeOffset StartUtc { get; init; }
    public required DateTimeOffset EndUtc { get; init; }
}

public sealed record CalendarEventListResult
{
    public required bool Success { get; init; }
    public IReadOnlyList<CalendarEventSummary>? Events { get; init; }
    public string? Error { get; init; }
}

public sealed record CreateEventRequest
{
    public required string Title { get; init; }
    public required DateTimeOffset StartUtc { get; init; }
    public required DateTimeOffset EndUtc { get; init; }
}

public sealed record CreateEventResult
{
    public required bool Success { get; init; }
    public string? EventId { get; init; }
    public string? Error { get; init; }
}

public interface IEmailCalendarOperations
{
    EmailCalendarProviderKind Kind { get; }
    Task<EmailListResult> ListInboxAsync(string accessToken, int maxResults, CancellationToken ct);
    Task<SendEmailResult> SendEmailAsync(string accessToken, SendEmailRequest request, CancellationToken ct);
    Task<CalendarEventListResult> ListUpcomingEventsAsync(string accessToken, int maxResults, CancellationToken ct);
    Task<CreateEventResult> CreateEventAsync(string accessToken, CreateEventRequest request, CancellationToken ct);
}
