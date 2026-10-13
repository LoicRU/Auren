using System.Net;
using System.Text;
using System.Text.Json;
using Auren.Contracts;
using Auren.Contracts.Sqlite;
using Auren.EmailCalendar;
using Auren.Secrets;

// Same no-framework harness as every other *.Tests project in this repo.

var results = new List<(string Name, bool Passed, string Detail)>();

{
    var (passed, detail) = TestGoogleBuildAuthorizationUrlIncludesOfflinePrompt();
    results.Add(("google authorize url: includes access_type=offline, prompt=consent, scope and state", passed, detail));
}
{
    var (passed, detail) = TestGoogleExchangeCodeNominal();
    results.Add(("google exchange: nominal code exchange returns a token set with real expiry", passed, detail));
}
{
    var (passed, detail) = TestGoogleNotConfiguredIsHonestFailure();
    results.Add(("google not configured: missing client_id/secret fails cleanly, no exception", passed, detail));
}
{
    var (passed, detail) = TestMicrosoftRefreshPreservesRefreshTokenWhenOmitted();
    results.Add(("microsoft refresh: a response without a new refresh_token keeps the previous one", passed, detail));
}
{
    var (passed, detail) = TestOAuthErrorIsSurfacedNotThrown();
    results.Add(("oauth http error: a 400 response surfaces the provider's error_description, no exception", passed, detail));
}
{
    var (passed, detail) = TestConnectionManagerFullConnectAndReadBack();
    results.Add(("connection manager nominal: start → complete connect → stored tokens readable as a valid access token", passed, detail));
}
{
    var (passed, detail) = TestConnectionManagerPermissionRefusal();
    results.Add(("connection manager refusal: a caller without a grant cannot start a connect flow", passed, detail));
}
{
    var (passed, detail) = TestConnectionManagerAutoRefreshesNearExpiry();
    results.Add(("connection manager refresh: a near-expiry token is refreshed transparently and the new one is persisted", passed, detail));
}
{
    var (passed, detail) = TestConnectionManagerDisconnectRemovesToken();
    results.Add(("connection manager disconnect: removes the stored token; a subsequent read fails as not_connected", passed, detail));
}
{
    var (passed, detail) = TestConnectionManagerRespectsEmergencyFreeze();
    results.Add(("connection manager zero-cloud: Network freeze blocks connect — the same structural gate ModelRouter relies on", passed, detail));
}
{
    var (passed, detail) = TestGoogleListInboxNominal();
    results.Add(("google list inbox: real two-step list+detail shape is parsed into subject/from/snippet/date", passed, detail));
}
{
    var (passed, detail) = TestGoogleSendEmailEncodesRfc2822AsBase64Url();
    results.Add(("google send email: the raw field is a correctly base64url-encoded RFC 2822 message", passed, detail));
}
{
    var (passed, detail) = TestGoogleCreateAndListCalendarEvent();
    results.Add(("google calendar: create event round-trips an id, list events parses start/end", passed, detail));
}
{
    var (passed, detail) = TestMicrosoftListInboxNominal();
    results.Add(("microsoft list inbox: a Graph $select response is parsed into subject/from/snippet/date", passed, detail));
}
{
    var (passed, detail) = TestMicrosoftSendEmailHandlesEmptyAcceptedResponse();
    results.Add(("microsoft send email: a 202 Accepted with no body is a success with a null message id, not a parse error", passed, detail));
}
{
    var (passed, detail) = TestMicrosoftListEventsRequestsUtcAndParsesCorrectly();
    results.Add(("microsoft calendar: requests Prefer: outlook.timezone=\"UTC\" and parses the offset-less dateTime as UTC", passed, detail));
}
{
    var (passed, detail) = TestOperationsHttpErrorIsSurfacedNotThrown();
    results.Add(("operations http error: a real API error response surfaces cleanly, no exception", passed, detail));
}
{
    var (passed, detail) = TestGatewayEndToEndListAndSend();
    results.Add(("gateway nominal: a valid connection lets list_inbox and send_email both succeed through the real token+policy chain", passed, detail));
}
{
    var (passed, detail) = TestGatewaySendEmailPermissionRefusalIndependentFromListGrant();
    results.Add(("gateway refusal: a grant covering list_inbox does not implicitly grant send_email — each action is authorized independently", passed, detail));
}
{
    var (passed, detail) = TestGatewayFailsCleanlyWithoutAnyConnection();
    results.Add(("gateway not connected: calling any operation before a connect flow has completed fails honestly, no exception", passed, detail));
}

Console.WriteLine();
Console.WriteLine("=== Test summary ===");
var allPassed = true;
foreach (var (name, passed, detail) in results)
{
    Console.WriteLine($"[{(passed ? "PASS" : "FAIL")}] {name}{(detail.Length > 0 ? $" — {detail}" : "")}");
    allPassed &= passed;
}

return allPassed ? 0 : 1;

// ---- helpers ----

static string NewTempDir()
{
    var dir = Path.Combine(Path.GetTempPath(), "auren-emailcal-tests-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    return dir;
}

static (SecretsVault Vault, PolicyEngine Policy, AuditLog AuditLog, EmergencyFreeze Freeze, StructuredLogger Logger) NewVaultStack(
    IEnumerable<(ProcessRole Subject, string ResourcePattern, string[] Actions, RiskLevel MaxRisk)> grants)
{
    var dir = NewTempDir();
    var log = new StructuredLogger(ProcessRole.Core);

    var policyDb = new SqliteDatabase(Path.Combine(dir, "policy.db"));
    CoreMigrations.ApplyAll(policyDb, log);
    var freeze = new EmergencyFreeze(policyDb, log);
    var policy = new PolicyEngine(policyDb, log, new KillSwitch(policyDb, log), freeze);
    foreach (var g in grants)
        policy.GrantPermanent(g.Subject, g.ResourcePattern, g.Actions, g.MaxRisk, "test");

    var auditLog = new AuditLog(Path.Combine(dir, "audit.jsonl"), log);
    var protector = MasterKeyProtectorFactory.Create(dir, log);
    var keyRing = new KeyRing(Path.Combine(dir, "keyring.json"), protector, log);
    var vault = new SecretsVault(Path.Combine(dir, "vault.json"), keyRing, log, policy, auditLog);
    return (vault, policy, auditLog, freeze, log);
}

static OAuthClientConfig GoogleConfig(string? clientId = "google-client-id", string? clientSecret = "google-client-secret") => new()
{
    ClientId = clientId,
    ClientSecret = clientSecret,
    RedirectUri = "http://localhost:8080/oauth/google/callback",
    Scopes = ["https://www.googleapis.com/auth/gmail.readonly", "https://www.googleapis.com/auth/calendar"]
};

static OAuthClientConfig MicrosoftConfig(string? clientId = "ms-client-id", string? clientSecret = "ms-client-secret") => new()
{
    ClientId = clientId,
    ClientSecret = clientSecret,
    RedirectUri = "http://localhost:8080/oauth/microsoft/callback",
    Scopes = ["Mail.Read", "Calendars.ReadWrite", "offline_access"]
};

static EmailCalendarConnectionManager NewManager(
    SecretsVault vault, PolicyEngine policy, AuditLog auditLog, StructuredLogger logger,
    HttpMessageHandler googleHandler, HttpMessageHandler msHandler,
    TimeSpan? refreshMargin = null)
{
    var googleProvider = new GoogleOAuthProvider(new HttpClient(googleHandler));
    var msProvider = new MicrosoftOAuthProvider(new HttpClient(msHandler));
    var configs = new Dictionary<EmailCalendarProviderKind, OAuthClientConfig>
    {
        [EmailCalendarProviderKind.Google] = GoogleConfig(),
        [EmailCalendarProviderKind.Microsoft] = MicrosoftConfig()
    };
    return new EmailCalendarConnectionManager(
        [googleProvider, msProvider], configs, vault, policy, auditLog, logger, refreshMargin);
}

static EmailCalendarGateway NewGateway(
    EmailCalendarConnectionManager connections, PolicyEngine policy, AuditLog auditLog,
    HttpMessageHandler googleOpsHandler, HttpMessageHandler msOpsHandler)
{
    var googleOps = new GoogleEmailCalendarOperations(new HttpClient(googleOpsHandler));
    var msOps = new MicrosoftEmailCalendarOperations(new HttpClient(msOpsHandler));
    return new EmailCalendarGateway(connections, [googleOps, msOps], policy, auditLog);
}

(bool, string) TestGoogleBuildAuthorizationUrlIncludesOfflinePrompt()
{
    var provider = new GoogleOAuthProvider(new HttpClient(new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK))));
    var url = provider.BuildAuthorizationUrl(GoogleConfig(), state: "xyz-state");

    var ok = url.StartsWith("https://accounts.google.com/o/oauth2/v2/auth?", StringComparison.Ordinal)
        && url.Contains("access_type=offline")
        && url.Contains("prompt=consent")
        && url.Contains("state=xyz-state")
        && url.Contains(Uri.EscapeDataString("https://www.googleapis.com/auth/gmail.readonly"));

    return (ok, ok ? "" : $"url={url}");
}

(bool, string) TestGoogleExchangeCodeNominal()
{
    var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent("""{"access_token":"ya29.real-looking-token","refresh_token":"1//real-looking-refresh","expires_in":3599,"scope":"https://www.googleapis.com/auth/gmail.readonly"}""")
    });
    var provider = new GoogleOAuthProvider(new HttpClient(handler));

    var result = provider.ExchangeCodeAsync(GoogleConfig(), "auth-code-123", CancellationToken.None).GetAwaiter().GetResult();

    var ok = result.Success
        && result.Tokens is { AccessToken: "ya29.real-looking-token", RefreshToken: "1//real-looking-refresh" }
        && result.Tokens.ExpiresAtUtc > DateTimeOffset.UtcNow.AddMinutes(55)
        && handler.LastRequestBody is not null
        && handler.LastRequestBody.Contains("grant_type=authorization_code");

    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error} tokens={result.Tokens}");
}

(bool, string) TestGoogleNotConfiguredIsHonestFailure()
{
    var provider = new GoogleOAuthProvider(new HttpClient(new FakeHttpMessageHandler(_ => throw new InvalidOperationException("should never reach the network"))));
    var result = provider.ExchangeCodeAsync(GoogleConfig(clientId: null, clientSecret: null), "any-code", CancellationToken.None).GetAwaiter().GetResult();

    var ok = !result.Success && (result.Error?.StartsWith("provider_not_configured") ?? false);
    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error}");
}

(bool, string) TestMicrosoftRefreshPreservesRefreshTokenWhenOmitted()
{
    var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
    {
        // Microsoft response with no refresh_token field at all — the
        // real-world case this guards against.
        Content = new StringContent("""{"access_token":"new-access-token","expires_in":3600,"scope":"Mail.Read"}""")
    });
    var provider = new MicrosoftOAuthProvider(new HttpClient(handler));

    var result = provider.RefreshAsync(MicrosoftConfig(), "the-original-refresh-token", CancellationToken.None).GetAwaiter().GetResult();

    var ok = result.Success
        && result.Tokens?.AccessToken == "new-access-token"
        && result.Tokens.RefreshToken == "the-original-refresh-token";

    return (ok, ok ? "" : $"result.Success={result.Success} tokens={result.Tokens}");
}

(bool, string) TestOAuthErrorIsSurfacedNotThrown()
{
    var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.BadRequest)
    {
        Content = new StringContent("""{"error":"invalid_grant","error_description":"Code was already redeemed."}""")
    });
    var provider = new GoogleOAuthProvider(new HttpClient(handler));

    var result = provider.ExchangeCodeAsync(GoogleConfig(), "reused-code", CancellationToken.None).GetAwaiter().GetResult();

    var ok = !result.Success && (result.Error?.Contains("Code was already redeemed.") ?? false);
    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error}");
}

(bool, string) TestConnectionManagerFullConnectAndReadBack()
{
    var (vault, policy, auditLog, _, logger) = NewVaultStack(
    [
        (ProcessRole.Tools, "emailcal:Google:*", new[] { "connect", "read", "refresh" }, RiskLevel.Medium),
        // The connection manager's own "emailcal:*" grant is deliberately
        // independent from SecretsVault's internal "vault:*" grant — same
        // two-layer-authorization pattern as FileScopePolicy + PolicyEngine
        // in FileGateway. Both must be granted.
        (ProcessRole.Tools, "vault:emailcal/*", new[] { "read", "write" }, RiskLevel.High)
    ]);

    var tokenHandler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent("""{"access_token":"first-access-token","refresh_token":"first-refresh-token","expires_in":3600,"scope":"https://www.googleapis.com/auth/gmail.readonly"}""")
    });
    var manager = NewManager(vault, policy, auditLog, logger, tokenHandler, new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));

    var correlationId = Guid.NewGuid().ToString("N");
    var start = manager.StartConnect(ProcessRole.Tools, EmailCalendarProviderKind.Google, "user@example.com", "state-1", correlationId);
    var complete = manager.CompleteConnectAsync(ProcessRole.Tools, EmailCalendarProviderKind.Google, "user@example.com", "auth-code-from-redirect", correlationId, CancellationToken.None).GetAwaiter().GetResult();
    var token = manager.GetValidAccessTokenAsync(ProcessRole.Tools, EmailCalendarProviderKind.Google, "user@example.com", correlationId, CancellationToken.None).GetAwaiter().GetResult();

    var ok = start.Success && start.AuthorizationUrl is not null
        && complete.Success
        && token.Success && token.AccessToken == "first-access-token";

    return (ok, ok ? "" :
        $"start.Success={start.Success} complete.Success={complete.Success} complete.Error={complete.Error} token.Success={token.Success} token.Error={token.Error} token.AccessToken={token.AccessToken}");
}

(bool, string) TestConnectionManagerPermissionRefusal()
{
    // No grant at all for Auren.EmailCalendar.
    var (vault, policy, auditLog, _, logger) = NewVaultStack([]);
    var manager = NewManager(vault, policy, auditLog, logger,
        new FakeHttpMessageHandler(_ => throw new InvalidOperationException("should never be called")),
        new FakeHttpMessageHandler(_ => throw new InvalidOperationException("should never be called")));

    var result = manager.StartConnect(ProcessRole.Tools, EmailCalendarProviderKind.Google, "user@example.com", "state", Guid.NewGuid().ToString("N"));

    var ok = !result.Success && (result.Error?.StartsWith("policy_denied") ?? false) && result.AuthorizationUrl is null;
    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error}");
}

(bool, string) TestConnectionManagerAutoRefreshesNearExpiry()
{
    var (vault, policy, auditLog, _, logger) = NewVaultStack(
    [
        (ProcessRole.Tools, "emailcal:Google:*", new[] { "connect", "read", "refresh" }, RiskLevel.Medium),
        (ProcessRole.Tools, "vault:emailcal/*", new[] { "read", "write" }, RiskLevel.High)
    ]);

    var callCount = 0;
    var tokenHandler = new FakeHttpMessageHandler(_ =>
    {
        callCount++;
        // First call (the initial connect) issues a token that's already
        // inside the refresh margin (expires_in=30s, well under the 2-minute
        // default margin) — the very next read must trigger a real refresh
        // rather than handing back a token about to die.
        var body = callCount == 1
            ? """{"access_token":"about-to-expire-token","refresh_token":"refresh-token-1","expires_in":30,"scope":"x"}"""
            : """{"access_token":"freshly-refreshed-token","refresh_token":"refresh-token-2","expires_in":3600,"scope":"x"}""";
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
    });
    var manager = NewManager(vault, policy, auditLog, logger, tokenHandler, new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));

    var correlationId = Guid.NewGuid().ToString("N");
    manager.CompleteConnectAsync(ProcessRole.Tools, EmailCalendarProviderKind.Google, "user@example.com", "auth-code", correlationId, CancellationToken.None).GetAwaiter().GetResult();
    var token = manager.GetValidAccessTokenAsync(ProcessRole.Tools, EmailCalendarProviderKind.Google, "user@example.com", correlationId, CancellationToken.None).GetAwaiter().GetResult();

    var ok = token.Success && token.AccessToken == "freshly-refreshed-token" && callCount == 2;
    return (ok, ok ? "" : $"token.Success={token.Success} token.AccessToken={token.AccessToken} callCount={callCount}");
}

(bool, string) TestConnectionManagerDisconnectRemovesToken()
{
    var (vault, policy, auditLog, _, logger) = NewVaultStack(
    [
        (ProcessRole.Tools, "emailcal:Google:*", new[] { "connect", "read", "refresh", "disconnect" }, RiskLevel.High),
        (ProcessRole.Tools, "vault:emailcal/*", new[] { "read", "write", "delete" }, RiskLevel.High)
    ]);

    var tokenHandler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent("""{"access_token":"a-token","refresh_token":"a-refresh","expires_in":3600,"scope":"x"}""")
    });
    var manager = NewManager(vault, policy, auditLog, logger, tokenHandler, new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));

    var correlationId = Guid.NewGuid().ToString("N");
    manager.CompleteConnectAsync(ProcessRole.Tools, EmailCalendarProviderKind.Google, "user@example.com", "auth-code", correlationId, CancellationToken.None).GetAwaiter().GetResult();
    var disconnect = manager.Disconnect(ProcessRole.Tools, EmailCalendarProviderKind.Google, "user@example.com", correlationId);
    var afterDisconnect = manager.GetValidAccessTokenAsync(ProcessRole.Tools, EmailCalendarProviderKind.Google, "user@example.com", correlationId, CancellationToken.None).GetAwaiter().GetResult();

    var ok = disconnect.Success && !afterDisconnect.Success;
    return (ok, ok ? "" : $"disconnect.Success={disconnect.Success} afterDisconnect.Success={afterDisconnect.Success} afterDisconnect.Error={afterDisconnect.Error}");
}

(bool, string) TestConnectionManagerRespectsEmergencyFreeze()
{
    var (vault, policy, auditLog, freeze, logger) = NewVaultStack(
    [
        (ProcessRole.Tools, "emailcal:Google:*", new[] { "connect", "read", "refresh" }, RiskLevel.Medium)
    ]);
    var manager = NewManager(vault, policy, auditLog, logger,
        new FakeHttpMessageHandler(_ => throw new InvalidOperationException("should never be called while frozen")),
        new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));

    freeze.Freeze(FreezeCategory.Network, ProcessRole.Core, "zero-cloud test", Guid.NewGuid().ToString("N"));

    var result = manager.StartConnect(ProcessRole.Tools, EmailCalendarProviderKind.Google, "user@example.com", "state", Guid.NewGuid().ToString("N"));

    var ok = !result.Success && (result.Error?.Contains("category_frozen:Network") ?? false);
    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error}");
}

(bool, string) TestGoogleListInboxNominal()
{
    var handler = new FakeHttpMessageHandler(req =>
    {
        var url = req.RequestUri!.ToString();
        if (url.Contains("/messages?"))
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"messages":[{"id":"msg-1","threadId":"t-1"}],"resultSizeEstimate":1}""")
            };
        // The detail fetch for msg-1 — Gmail's list endpoint never
        // returns subject/from/snippet itself, so this second real call
        // is the only way to get them.
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""
                {"id":"msg-1","snippet":"Hello there, quick question about the roadmap.","internalDate":"1700000000000",
                 "payload":{"headers":[{"name":"Subject","value":"Quick question"},{"name":"From","value":"alice@example.com"}]}}
                """)
        };
    });
    var ops = new GoogleEmailCalendarOperations(new HttpClient(handler));

    var result = ops.ListInboxAsync("fake-access-token", 10, CancellationToken.None).GetAwaiter().GetResult();

    var ok = result.Success && result.Messages is { Count: 1 }
        && result.Messages[0].Id == "msg-1"
        && result.Messages[0].Subject == "Quick question"
        && result.Messages[0].From == "alice@example.com"
        && result.Messages[0].Snippet.StartsWith("Hello there", StringComparison.Ordinal)
        && result.Messages[0].ReceivedUtc == DateTimeOffset.FromUnixTimeMilliseconds(1700000000000);

    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error} messages={result.Messages?.Count}");
}

(bool, string) TestGoogleSendEmailEncodesRfc2822AsBase64Url()
{
    var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent("""{"id":"sent-msg-1","threadId":"t-1"}""")
    });
    var ops = new GoogleEmailCalendarOperations(new HttpClient(handler));

    var result = ops.SendEmailAsync("fake-access-token",
        new SendEmailRequest { To = "bob@example.com", Subject = "Hi", Body = "How are you?" },
        CancellationToken.None).GetAwaiter().GetResult();

    // Decode what was actually sent on the wire to prove the "raw" field
    // really is the RFC 2822 message, not just a plausible-looking string.
    using var doc = JsonDocument.Parse(handler.LastRequestBody!);
    var raw = doc.RootElement.GetProperty("raw").GetString()!;
    var padded = raw.Replace('-', '+').Replace('_', '/');
    padded += new string('=', (4 - padded.Length % 4) % 4);
    var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(padded));

    var ok = result.Success && result.MessageId == "sent-msg-1"
        && decoded.Contains("To: bob@example.com", StringComparison.Ordinal)
        && decoded.Contains("Subject: Hi", StringComparison.Ordinal)
        && decoded.Contains("How are you?", StringComparison.Ordinal);

    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error} decoded={decoded}");
}

(bool, string) TestGoogleCreateAndListCalendarEvent()
{
    var start = new DateTimeOffset(2026, 10, 14, 9, 0, 0, TimeSpan.Zero);
    var end = start.AddMinutes(30);

    var createHandler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent("""{"id":"evt-1","summary":"Standup","start":{"dateTime":"2026-10-14T09:00:00Z"},"end":{"dateTime":"2026-10-14T09:30:00Z"}}""")
    });
    var createResult = new GoogleEmailCalendarOperations(new HttpClient(createHandler))
        .CreateEventAsync("token", new CreateEventRequest { Title = "Standup", StartUtc = start, EndUtc = end }, CancellationToken.None)
        .GetAwaiter().GetResult();

    var listHandler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent("""{"items":[{"id":"evt-1","summary":"Standup","start":{"dateTime":"2026-10-14T09:00:00Z"},"end":{"dateTime":"2026-10-14T09:30:00Z"}}]}""")
    });
    var listResult = new GoogleEmailCalendarOperations(new HttpClient(listHandler))
        .ListUpcomingEventsAsync("token", 10, CancellationToken.None)
        .GetAwaiter().GetResult();

    var ok = createResult.Success && createResult.EventId == "evt-1"
        && listResult.Success && listResult.Events is { Count: 1 }
        && listResult.Events[0].Title == "Standup"
        && listResult.Events[0].StartUtc == start
        && listResult.Events[0].EndUtc == end;

    return (ok, ok ? "" :
        $"createResult.Success={createResult.Success} createResult.Error={createResult.Error} listResult.Success={listResult.Success} listResult.Error={listResult.Error}");
}

(bool, string) TestMicrosoftListInboxNominal()
{
    var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent("""
            {"value":[{"id":"msg-1","subject":"Weekly sync","from":{"emailAddress":{"name":"Alice","address":"alice@example.com"}},"bodyPreview":"Here's the agenda for this week.","receivedDateTime":"2026-10-13T08:00:00Z"}]}
            """)
    });
    var ops = new MicrosoftEmailCalendarOperations(new HttpClient(handler));

    var result = ops.ListInboxAsync("fake-access-token", 10, CancellationToken.None).GetAwaiter().GetResult();

    var ok = result.Success && result.Messages is { Count: 1 }
        && result.Messages[0].Subject == "Weekly sync"
        && result.Messages[0].From == "alice@example.com"
        && result.Messages[0].Snippet.StartsWith("Here's the agenda", StringComparison.Ordinal)
        && result.Messages[0].ReceivedUtc == DateTimeOffset.Parse("2026-10-13T08:00:00Z");

    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error}");
}

(bool, string) TestMicrosoftSendEmailHandlesEmptyAcceptedResponse()
{
    // Graph's real sendMail response shape: 202 Accepted, empty body.
    var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Accepted));
    var ops = new MicrosoftEmailCalendarOperations(new HttpClient(handler));

    var result = ops.SendEmailAsync("fake-access-token",
        new SendEmailRequest { To = "x@example.com", Subject = "s", Body = "b" },
        CancellationToken.None).GetAwaiter().GetResult();

    var ok = result.Success && result.MessageId is null;
    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error} result.MessageId={result.MessageId}");
}

(bool, string) TestMicrosoftListEventsRequestsUtcAndParsesCorrectly()
{
    var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
    {
        // Graph's real shape when Prefer: outlook.timezone="UTC" is honored:
        // dateTime has NO offset, a separate timeZone field says "UTC".
        Content = new StringContent("""{"value":[{"id":"evt-1","subject":"Planning","start":{"dateTime":"2026-10-14T09:00:00.0000000","timeZone":"UTC"},"end":{"dateTime":"2026-10-14T10:00:00.0000000","timeZone":"UTC"}}]}""")
    });
    var ops = new MicrosoftEmailCalendarOperations(new HttpClient(handler));

    var result = ops.ListUpcomingEventsAsync("fake-access-token", 10, CancellationToken.None).GetAwaiter().GetResult();

    var preferHeaderSent = handler.LastRequest?.Headers.TryGetValues("Prefer", out var values) == true
        && values.Contains("outlook.timezone=\"UTC\"");

    var ok = result.Success && result.Events is { Count: 1 }
        && result.Events[0].Title == "Planning"
        && result.Events[0].StartUtc == new DateTimeOffset(2026, 10, 14, 9, 0, 0, TimeSpan.Zero)
        && result.Events[0].EndUtc == new DateTimeOffset(2026, 10, 14, 10, 0, 0, TimeSpan.Zero)
        && preferHeaderSent;

    return (ok, ok ? "" :
        $"result.Success={result.Success} preferHeaderSent={preferHeaderSent} start={result.Events?.FirstOrDefault()?.StartUtc}");
}

(bool, string) TestOperationsHttpErrorIsSurfacedNotThrown()
{
    var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden)
    {
        Content = new StringContent("""{"error":{"code":"insufficientPermissions","message":"The token does not have the required scope."}}""")
    });
    var ops = new MicrosoftEmailCalendarOperations(new HttpClient(handler));

    var result = ops.ListInboxAsync("fake-access-token", 10, CancellationToken.None).GetAwaiter().GetResult();

    var ok = !result.Success && (result.Error?.Contains("required scope") ?? false);
    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error}");
}

(bool, string) TestGatewayEndToEndListAndSend()
{
    var (vault, policy, auditLog, _, logger) = NewVaultStack(
    [
        (ProcessRole.Tools, "emailcal:Google:*", new[] { "connect", "read", "refresh", "list_inbox", "send_email" }, RiskLevel.High),
        (ProcessRole.Tools, "vault:emailcal/*", new[] { "read", "write" }, RiskLevel.High)
    ]);

    var tokenHandler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent("""{"access_token":"gmail-access-token","refresh_token":"gmail-refresh-token","expires_in":3600,"scope":"x"}""")
    });
    var connections = NewManager(vault, policy, auditLog, logger, tokenHandler, new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));

    var correlationId = Guid.NewGuid().ToString("N");
    var connect = connections.CompleteConnectAsync(ProcessRole.Tools, EmailCalendarProviderKind.Google, "user@example.com", "auth-code", correlationId, CancellationToken.None).GetAwaiter().GetResult();

    var googleOpsHandler = new FakeHttpMessageHandler(req =>
    {
        var url = req.RequestUri!.ToString();
        if (url.Contains("/messages/send"))
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"id":"sent-1"}""") };
        if (url.Contains("/messages?"))
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"messages":[{"id":"msg-1"}]}""") };
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"id":"msg-1","snippet":"hi","internalDate":"1700000000000","payload":{"headers":[{"name":"Subject","value":"Hi"},{"name":"From","value":"a@b.com"}]}}""")
        };
    });
    var gateway = NewGateway(connections, policy, auditLog, googleOpsHandler, new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));

    var listResult = gateway.ListInboxAsync(ProcessRole.Tools, EmailCalendarProviderKind.Google, "user@example.com", 10, correlationId, CancellationToken.None).GetAwaiter().GetResult();
    var sendResult = gateway.SendEmailAsync(ProcessRole.Tools, EmailCalendarProviderKind.Google, "user@example.com",
        new SendEmailRequest { To = "x@y.com", Subject = "s", Body = "b" }, correlationId, CancellationToken.None).GetAwaiter().GetResult();

    var ok = connect.Success
        && listResult.Success && listResult.Messages is { Count: 1 }
        && sendResult.Success && sendResult.MessageId == "sent-1";

    return (ok, ok ? "" :
        $"connect.Success={connect.Success} listResult.Success={listResult.Success} listResult.Error={listResult.Error} sendResult.Success={sendResult.Success} sendResult.Error={sendResult.Error}");
}

(bool, string) TestGatewaySendEmailPermissionRefusalIndependentFromListGrant()
{
    var (vault, policy, auditLog, _, logger) = NewVaultStack(
    [
        // Deliberately no "send_email" action in this grant.
        (ProcessRole.Tools, "emailcal:Google:*", new[] { "connect", "read", "refresh", "list_inbox" }, RiskLevel.Medium),
        (ProcessRole.Tools, "vault:emailcal/*", new[] { "read", "write" }, RiskLevel.High)
    ]);

    var tokenHandler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent("""{"access_token":"gmail-access-token","refresh_token":"gmail-refresh-token","expires_in":3600,"scope":"x"}""")
    });
    var connections = NewManager(vault, policy, auditLog, logger, tokenHandler, new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));
    var correlationId = Guid.NewGuid().ToString("N");
    connections.CompleteConnectAsync(ProcessRole.Tools, EmailCalendarProviderKind.Google, "user@example.com", "auth-code", correlationId, CancellationToken.None).GetAwaiter().GetResult();

    var gateway = NewGateway(connections, policy, auditLog,
        new FakeHttpMessageHandler(_ => throw new InvalidOperationException("send_email should never reach the network without a matching grant")),
        new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));

    var sendResult = gateway.SendEmailAsync(ProcessRole.Tools, EmailCalendarProviderKind.Google, "user@example.com",
        new SendEmailRequest { To = "x@y.com", Subject = "s", Body = "b" }, correlationId, CancellationToken.None).GetAwaiter().GetResult();

    var ok = !sendResult.Success && (sendResult.Error?.StartsWith("policy_denied") ?? false);
    return (ok, ok ? "" : $"sendResult.Success={sendResult.Success} sendResult.Error={sendResult.Error}");
}

(bool, string) TestGatewayFailsCleanlyWithoutAnyConnection()
{
    var (vault, policy, auditLog, _, logger) = NewVaultStack(
    [
        (ProcessRole.Tools, "emailcal:Google:*", new[] { "connect", "read", "refresh", "list_inbox" }, RiskLevel.Medium),
        (ProcessRole.Tools, "vault:emailcal/*", new[] { "read", "write" }, RiskLevel.High)
    ]);
    var connections = NewManager(vault, policy, auditLog, logger,
        new FakeHttpMessageHandler(_ => throw new InvalidOperationException("should never reach the network: nothing was ever connected")),
        new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));
    var gateway = NewGateway(connections, policy, auditLog,
        new FakeHttpMessageHandler(_ => throw new InvalidOperationException("should never reach the network: nothing was ever connected")),
        new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));

    var result = gateway.ListInboxAsync(ProcessRole.Tools, EmailCalendarProviderKind.Google, "never-connected@gmail.com", 10, Guid.NewGuid().ToString("N"), CancellationToken.None).GetAwaiter().GetResult();

    var ok = !result.Success && result.Error is not null;
    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error}");
}

sealed class FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public HttpRequestMessage? LastRequest { get; private set; }
    public string? LastRequestBody { get; private set; }
    public int CallCount { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        CallCount++;
        LastRequest = request;
        LastRequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        return respond(request);
    }
}
