using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Auren.EmailCalendar;

/// <summary>
/// Real calls to the Gmail API and Google Calendar API (both REST, both
/// under the same OAuth scopes requested by <see cref="GoogleOAuthProvider"/>).
/// Listing inbox messages genuinely costs N+1 HTTP calls — Gmail's list
/// endpoint only returns message IDs, never subject/from/snippet — this
/// is the real API shape, not a simplification to save calls.
/// </summary>
public sealed class GoogleEmailCalendarOperations : IEmailCalendarOperations
{
    private const string GmailBase = "https://gmail.googleapis.com/gmail/v1/users/me";
    private const string CalendarBase = "https://www.googleapis.com/calendar/v3/calendars/primary";

    private readonly HttpClient _httpClient;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public GoogleEmailCalendarOperations(HttpClient httpClient) => _httpClient = httpClient;

    public EmailCalendarProviderKind Kind => EmailCalendarProviderKind.Google;

    public async Task<EmailListResult> ListInboxAsync(string accessToken, int maxResults, CancellationToken ct)
    {
        try
        {
            var listResponse = await SendAsync(HttpMethod.Get,
                $"{GmailBase}/messages?maxResults={maxResults}&labelIds=INBOX", accessToken, body: null, ct);
            if (!listResponse.Ok)
                return new EmailListResult { Success = false, Error = listResponse.Error };

            var list = JsonSerializer.Deserialize<GmailMessageListResponse>(listResponse.Body!, JsonOptions);
            if (list?.Messages is null || list.Messages.Count == 0)
                return new EmailListResult { Success = true, Messages = [] };

            var summaries = new List<EmailSummary>(list.Messages.Count);
            foreach (var m in list.Messages)
            {
                var detail = await SendAsync(HttpMethod.Get,
                    $"{GmailBase}/messages/{m.Id}?format=metadata&metadataHeaders=Subject&metadataHeaders=From", accessToken, body: null, ct);
                if (!detail.Ok)
                    return new EmailListResult { Success = false, Error = detail.Error };

                var msg = JsonSerializer.Deserialize<GmailMessageDetail>(detail.Body!, JsonOptions);
                if (msg is null) continue;

                var headers = msg.Payload?.Headers ?? [];
                summaries.Add(new EmailSummary
                {
                    Id = msg.Id ?? m.Id ?? "",
                    Subject = headers.FirstOrDefault(h => h.Name == "Subject")?.Value ?? "(no subject)",
                    From = headers.FirstOrDefault(h => h.Name == "From")?.Value ?? "(unknown sender)",
                    Snippet = msg.Snippet ?? "",
                    // Gmail returns internalDate as a string of epoch milliseconds — an
                    // intentionally odd shape in their API, not something this code invented.
                    ReceivedUtc = long.TryParse(msg.InternalDate, out var ms)
                        ? DateTimeOffset.FromUnixTimeMilliseconds(ms)
                        : DateTimeOffset.UtcNow
                });
            }

            return new EmailListResult { Success = true, Messages = summaries };
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return new EmailListResult { Success = false, Error = "timeout" }; }
        catch (HttpRequestException ex) { return new EmailListResult { Success = false, Error = $"network_error: {ex.Message}" }; }
    }

    public async Task<SendEmailResult> SendEmailAsync(string accessToken, SendEmailRequest request, CancellationToken ct)
    {
        try
        {
            var raw = BuildRawRfc2822Message(request);
            var body = JsonSerializer.Serialize(new GmailSendRequest { Raw = raw }, JsonOptions);

            var response = await SendAsync(HttpMethod.Post, $"{GmailBase}/messages/send", accessToken, body, ct);
            if (!response.Ok)
                return new SendEmailResult { Success = false, Error = response.Error };

            var parsed = JsonSerializer.Deserialize<GmailSendResponse>(response.Body!, JsonOptions);
            return new SendEmailResult { Success = true, MessageId = parsed?.Id };
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return new SendEmailResult { Success = false, Error = "timeout" }; }
        catch (HttpRequestException ex) { return new SendEmailResult { Success = false, Error = $"network_error: {ex.Message}" }; }
    }

    public async Task<CalendarEventListResult> ListUpcomingEventsAsync(string accessToken, int maxResults, CancellationToken ct)
    {
        try
        {
            var timeMin = Uri.EscapeDataString(DateTimeOffset.UtcNow.ToString("o"));
            var response = await SendAsync(HttpMethod.Get,
                $"{CalendarBase}/events?maxResults={maxResults}&orderBy=startTime&singleEvents=true&timeMin={timeMin}", accessToken, body: null, ct);
            if (!response.Ok)
                return new CalendarEventListResult { Success = false, Error = response.Error };

            var parsed = JsonSerializer.Deserialize<GoogleCalendarEventListResponse>(response.Body!, JsonOptions);
            var events = (parsed?.Items ?? [])
                .Where(e => e.Start?.DateTime is not null && e.End?.DateTime is not null)
                .Select(e => new CalendarEventSummary
                {
                    Id = e.Id ?? "",
                    Title = e.Summary ?? "(no title)",
                    StartUtc = DateTimeOffset.Parse(e.Start!.DateTime!),
                    EndUtc = DateTimeOffset.Parse(e.End!.DateTime!)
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
            var payload = new GoogleCalendarEvent
            {
                Summary = request.Title,
                Start = new GoogleCalendarEventTime { DateTime = request.StartUtc.ToString("o") },
                End = new GoogleCalendarEventTime { DateTime = request.EndUtc.ToString("o") }
            };
            var body = JsonSerializer.Serialize(payload, JsonOptions);

            var response = await SendAsync(HttpMethod.Post, $"{CalendarBase}/events", accessToken, body, ct);
            if (!response.Ok)
                return new CreateEventResult { Success = false, Error = response.Error };

            var parsed = JsonSerializer.Deserialize<GoogleCalendarEvent>(response.Body!, JsonOptions);
            return new CreateEventResult { Success = true, EventId = parsed?.Id };
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return new CreateEventResult { Success = false, Error = "timeout" }; }
        catch (HttpRequestException ex) { return new CreateEventResult { Success = false, Error = $"network_error: {ex.Message}" }; }
    }

    /// <summary>A minimal RFC 2822 message — just the headers Gmail's
    /// <c>send</c> endpoint requires, base64url-encoded per its
    /// documented <c>raw</c> field format (standard base64 with
    /// +/ swapped for -_ and no padding).</summary>
    private static string BuildRawRfc2822Message(SendEmailRequest request)
    {
        var mime = $"To: {request.To}\r\nSubject: {request.Subject}\r\nContent-Type: text/plain; charset=\"UTF-8\"\r\n\r\n{request.Body}";
        var bytes = Encoding.UTF8.GetBytes(mime);
        return Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    private async Task<(bool Ok, string? Body, string? Error)> SendAsync(HttpMethod method, string url, string accessToken, string? body, CancellationToken ct)
    {
        using var httpRequest = new HttpRequestMessage(method, url);
        httpRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        if (body is not null)
            httpRequest.Content = new StringContent(body, Encoding.UTF8, "application/json");

        using var response = await _httpClient.SendAsync(httpRequest, ct);
        var responseBody = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            return (false, null, $"gmail_api_error: {TryExtractError(responseBody) ?? $"HTTP {(int)response.StatusCode}"}");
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

    private sealed class GmailMessageListResponse
    {
        public List<GmailMessageRef>? Messages { get; init; }
    }

    private sealed class GmailMessageRef
    {
        public string? Id { get; init; }
    }

    private sealed class GmailMessageDetail
    {
        public string? Id { get; init; }
        public string? Snippet { get; init; }
        [JsonPropertyName("internalDate")]
        public string? InternalDate { get; init; }
        public GmailPayload? Payload { get; init; }
    }

    private sealed class GmailPayload
    {
        public List<GmailHeader>? Headers { get; init; }
    }

    private sealed class GmailHeader
    {
        public string? Name { get; init; }
        public string? Value { get; init; }
    }

    private sealed class GmailSendRequest
    {
        public required string Raw { get; init; }
    }

    private sealed class GmailSendResponse
    {
        public string? Id { get; init; }
    }

    private sealed class GoogleCalendarEventListResponse
    {
        public List<GoogleCalendarEvent>? Items { get; init; }
    }

    private sealed class GoogleCalendarEvent
    {
        public string? Id { get; init; }
        public string? Summary { get; init; }
        public GoogleCalendarEventTime? Start { get; init; }
        public GoogleCalendarEventTime? End { get; init; }
    }

    private sealed class GoogleCalendarEventTime
    {
        public string? DateTime { get; init; }
    }
}
