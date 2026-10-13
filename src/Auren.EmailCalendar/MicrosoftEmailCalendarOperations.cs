using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Auren.EmailCalendar;

/// <summary>
/// Real calls to Microsoft Graph's Mail and Calendar endpoints — a
/// single round trip per operation (unlike Gmail: Graph's own
/// <c>$select</c> query parameter returns the fields this code needs
/// directly in the list response, no N+1 needed). <c>Prefer:
/// outlook.timezone="UTC"</c> is sent on every calendar read so event
/// times come back unambiguous rather than in the user's own mailbox
/// time zone, which this code has no reliable way to interpret otherwise.
/// </summary>
public sealed class MicrosoftEmailCalendarOperations : IEmailCalendarOperations
{
    private const string GraphBase = "https://graph.microsoft.com/v1.0/me";

    private readonly HttpClient _httpClient;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public MicrosoftEmailCalendarOperations(HttpClient httpClient) => _httpClient = httpClient;

    public EmailCalendarProviderKind Kind => EmailCalendarProviderKind.Microsoft;

    public async Task<EmailListResult> ListInboxAsync(string accessToken, int maxResults, CancellationToken ct)
    {
        try
        {
            var response = await SendAsync(HttpMethod.Get,
                $"{GraphBase}/messages?$top={maxResults}&$select=subject,from,bodyPreview,receivedDateTime&$orderby=receivedDateTime desc",
                accessToken, body: null, ct);
            if (!response.Ok)
                return new EmailListResult { Success = false, Error = response.Error };

            var parsed = JsonSerializer.Deserialize<GraphMessageListResponse>(response.Body!, JsonOptions);
            var messages = (parsed?.Value ?? []).Select(m => new EmailSummary
            {
                Id = m.Id ?? "",
                Subject = m.Subject ?? "(no subject)",
                From = m.From?.EmailAddress?.Address ?? "(unknown sender)",
                Snippet = m.BodyPreview ?? "",
                ReceivedUtc = m.ReceivedDateTime ?? DateTimeOffset.UtcNow
            }).ToList();

            return new EmailListResult { Success = true, Messages = messages };
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return new EmailListResult { Success = false, Error = "timeout" }; }
        catch (HttpRequestException ex) { return new EmailListResult { Success = false, Error = $"network_error: {ex.Message}" }; }
    }

    public async Task<SendEmailResult> SendEmailAsync(string accessToken, SendEmailRequest request, CancellationToken ct)
    {
        try
        {
            var payload = new GraphSendMailRequest
            {
                Message = new GraphMessagePayload
                {
                    Subject = request.Subject,
                    Body = new GraphItemBody { ContentType = "Text", Content = request.Body },
                    ToRecipients = [new GraphRecipient { EmailAddress = new GraphEmailAddress { Address = request.To } }]
                }
            };
            var body = JsonSerializer.Serialize(payload, JsonOptions);

            var response = await SendAsync(HttpMethod.Post, $"{GraphBase}/sendMail", accessToken, body, ct);
            if (!response.Ok)
                return new SendEmailResult { Success = false, Error = response.Error };

            // Graph's sendMail returns 202 Accepted with an empty body — no
            // message id to report, by design of the API, not a parsing gap.
            return new SendEmailResult { Success = true, MessageId = null };
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return new SendEmailResult { Success = false, Error = "timeout" }; }
        catch (HttpRequestException ex) { return new SendEmailResult { Success = false, Error = $"network_error: {ex.Message}" }; }
    }

    public async Task<CalendarEventListResult> ListUpcomingEventsAsync(string accessToken, int maxResults, CancellationToken ct)
    {
        try
        {
            var nowIso = Uri.EscapeDataString(DateTimeOffset.UtcNow.ToString("o"));
            var response = await SendAsync(HttpMethod.Get,
                $"{GraphBase}/events?$top={maxResults}&$select=subject,start,end&$orderby=start/dateTime&$filter=end/dateTime ge '{nowIso}'",
                accessToken, body: null, ct, preferUtc: true);
            if (!response.Ok)
                return new CalendarEventListResult { Success = false, Error = response.Error };

            var parsed = JsonSerializer.Deserialize<GraphEventListResponse>(response.Body!, JsonOptions);
            var events = (parsed?.Value ?? [])
                .Where(e => e.Start?.DateTime is not null && e.End?.DateTime is not null)
                .Select(e => new CalendarEventSummary
                {
                    Id = e.Id ?? "",
                    Title = e.Subject ?? "(no title)",
                    StartUtc = ParseGraphUtc(e.Start!.DateTime!),
                    EndUtc = ParseGraphUtc(e.End!.DateTime!)
                })
                .ToList();

            return new CalendarEventListResult { Success = true, Events = events };
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return new CalendarEventListResult { Success = false, Error = "timeout" }; }
        catch (HttpRequestException ex) { return new CalendarEventListResult { Success = false, Error = $"network_error: {ex.Message}" }; }
    }

    public async Task<CreateEventResult> CreateEventAsync(string accessToken, CreateEventRequest request, CancellationToken ct)
    {
        try
        {
            var payload = new GraphEvent
            {
                Subject = request.Title,
                Start = new GraphDateTimeTimeZone { DateTime = request.StartUtc.ToString("o"), TimeZone = "UTC" },
                End = new GraphDateTimeTimeZone { DateTime = request.EndUtc.ToString("o"), TimeZone = "UTC" }
            };
            var body = JsonSerializer.Serialize(payload, JsonOptions);

            var response = await SendAsync(HttpMethod.Post, $"{GraphBase}/events", accessToken, body, ct);
            if (!response.Ok)
                return new CreateEventResult { Success = false, Error = response.Error };

            var parsed = JsonSerializer.Deserialize<GraphEvent>(response.Body!, JsonOptions);
            return new CreateEventResult { Success = true, EventId = parsed?.Id };
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return new CreateEventResult { Success = false, Error = "timeout" }; }
        catch (HttpRequestException ex) { return new CreateEventResult { Success = false, Error = $"network_error: {ex.Message}" }; }
    }

    // Graph returns a plain "2026-10-13T18:00:00.0000000" with no offset
    // when the timezone is UTC (requested via the Prefer header below) —
    // DateTimeOffset.Parse would otherwise interpret it using the local
    // machine's offset, which is wrong here.
    private static DateTimeOffset ParseGraphUtc(string graphDateTime) =>
        new(System.DateTime.Parse(graphDateTime, null, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal));

    private async Task<(bool Ok, string? Body, string? Error)> SendAsync(HttpMethod method, string url, string accessToken, string? body, CancellationToken ct, bool preferUtc = false)
    {
        using var httpRequest = new HttpRequestMessage(method, url);
        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (preferUtc)
            httpRequest.Headers.Add("Prefer", "outlook.timezone=\"UTC\"");
        if (body is not null)
            httpRequest.Content = new StringContent(body, Encoding.UTF8, "application/json");

        using var response = await _httpClient.SendAsync(httpRequest, ct);
        var responseBody = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            return (false, null, $"graph_api_error: {TryExtractError(responseBody) ?? $"HTTP {(int)response.StatusCode}"}");
        return (true, responseBody, null);
    }

    private static string? TryExtractError(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var err) && err.TryGetProperty("message", out var msg))
                return msg.GetString();
        }
        catch (JsonException) { /* non-JSON error body, fall through */ }
        return null;
    }

    private sealed class GraphMessageListResponse
    {
        public List<GraphMessage>? Value { get; init; }
    }

    private sealed class GraphMessage
    {
        public string? Id { get; init; }
        public string? Subject { get; init; }
        public GraphRecipient? From { get; init; }
        public string? BodyPreview { get; init; }
        public DateTimeOffset? ReceivedDateTime { get; init; }
    }

    private sealed class GraphRecipient
    {
        public GraphEmailAddress? EmailAddress { get; init; }
    }

    private sealed class GraphEmailAddress
    {
        public string? Name { get; init; }
        public string? Address { get; init; }
    }

    private sealed class GraphSendMailRequest
    {
        public required GraphMessagePayload Message { get; init; }
    }

    private sealed class GraphMessagePayload
    {
        public required string Subject { get; init; }
        public required GraphItemBody Body { get; init; }
        public required List<GraphRecipient> ToRecipients { get; init; }
    }

    private sealed class GraphItemBody
    {
        public required string ContentType { get; init; }
        public required string Content { get; init; }
    }

    private sealed class GraphEventListResponse
    {
        public List<GraphEvent>? Value { get; init; }
    }

    private sealed class GraphEvent
    {
        public string? Id { get; init; }
        public string? Subject { get; init; }
        public GraphDateTimeTimeZone? Start { get; init; }
        public GraphDateTimeTimeZone? End { get; init; }
    }

    private sealed class GraphDateTimeTimeZone
    {
        public string? DateTime { get; init; }
        public string? TimeZone { get; init; }
    }
}
