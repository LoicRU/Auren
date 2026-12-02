using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;

// Same no-framework, real-process philosophy as the rest of this repo:
// Auren.Onboarding.dll is started as a genuine child process listening
// on a real port, exercised with real HTTP calls via HttpClient, then
// killed — no WebApplicationFactory (that's a NuGet package this
// environment can't fetch), no in-process test host, no mocked HTTP.

var results = new List<(string Name, bool Passed, string Detail)>();
var port = 5311; // distinct from the manual verification port, avoids collisions with a leftover process
var baseUrl = $"http://127.0.0.1:{port}";
var dllPath = FindOnboardingDll();
var stateDir = Path.Combine(Path.GetDirectoryName(dllPath)!, "onboarding-state");

Process? server = null;
try
{
    if (Directory.Exists(stateDir)) Directory.Delete(stateDir, recursive: true);
    server = StartServer(dllPath, port);
    await WaitUntilReady(baseUrl, TimeSpan.FromSeconds(15));

    using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };

    {
        var (passed, detail) = await TestStatusReturnsRealHardwareFields(http);
        results.Add(("status endpoint: returns real, plausible hardware fields, not placeholders", passed, detail));
    }
    {
        var (passed, detail) = await TestIndexPageIsActuallyServed(http);
        results.Add(("static files: GET / actually serves the real index.html with a 200, not a 404", passed, detail));
    }
    {
        var (passed, detail) = await TestTokensCssIsServedAndReferencedBeforeStyleCss(http);
        results.Add(("design tokens: GET /tokens.css actually serves real token definitions, and GET / references it before style.css", passed, detail));
    }
    {
        var (passed, detail) = await TestAdaptiveHomeDetectsFreshState(http);
        results.Add(("adaptive home (133): a brand-new onboarding genuinely reports exists=false, not a guessed/cached value", passed, detail));
    }
    {
        var (passed, detail) = await TestFullOnboardingFlow(http);
        results.Add(("onboarding flow nominal: create, modify (with accented text), undo — each step's real effect verified", passed, detail));
    }
    {
        var (passed, detail) = await TestNewFileRaceIsRefused(http);
        results.Add(("onboarding race (new file): a stale 'new file' execute after someone else created it is refused, content untouched", passed, detail));
    }
    {
        var (passed, detail) = await TestModifiedFileRaceIsRefused(http);
        results.Add(("onboarding race (modified file): a stale modification execute after someone else changed it is refused via FileGateway's own concurrency check", passed, detail));
    }
    {
        // Runs last on purpose: engaging the real Kill Switch denies every
        // other policy-gated action (file reads/writes included), so any
        // test placed after this one would spuriously fail. Resumes before
        // returning regardless of outcome, so a failed assertion here still
        // leaves the server in a clean, non-engaged state.
        var (passed, detail) = await TestSettingsKillSwitchTogglesRealState(http);
        results.Add(("settings (132): engaging/resuming the real Kill Switch via /api/settings is reflected live in /api/status, not a local-only toggle", passed, detail));
    }
}
finally
{
    if (server is { HasExited: false })
    {
        server.Kill(entireProcessTree: true);
        server.WaitForExit(2000);
    }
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

static string FindOnboardingDll()
{
    var candidate = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Auren.Onboarding", "bin", "Debug", "net8.0", "Auren.Onboarding.dll");
    var resolved = Path.GetFullPath(candidate);
    if (!File.Exists(resolved))
        throw new FileNotFoundException($"Auren.Onboarding.dll not found at {resolved} — build it first.");
    return resolved;
}

static Process StartServer(string dllPath, int port)
{
    // Not redirected: nothing here ever reads these streams, and a
    // redirected pipe nobody drains fills up and makes the server block
    // mid-request trying to write a log line — the same deadlock class
    // already found and fixed in the PowerShell-delegated interop (see
    // STATUS.md), just with Kestrel's own request logging as the trigger
    // instead of a big OCR/accessibility JSON payload.
    var psi = new ProcessStartInfo("dotnet", $"\"{dllPath}\"")
    {
        UseShellExecute = false,
    };
    psi.EnvironmentVariables["ASPNETCORE_URLS"] = $"http://127.0.0.1:{port}";
    return Process.Start(psi) ?? throw new InvalidOperationException("Failed to start Auren.Onboarding.dll");
}

static async Task WaitUntilReady(string baseUrl, TimeSpan timeout)
{
    using var http = new HttpClient();
    var deadline = DateTime.UtcNow + timeout;
    while (DateTime.UtcNow < deadline)
    {
        try
        {
            var response = await http.GetAsync($"{baseUrl}/api/status");
            if (response.IsSuccessStatusCode) return;
        }
        catch (HttpRequestException) { /* not up yet */ }
        await Task.Delay(200);
    }
    throw new TimeoutException($"Server at {baseUrl} did not become ready within {timeout}.");
}

async Task<(bool, string)> TestStatusReturnsRealHardwareFields(HttpClient http)
{
    var status = await http.GetFromJsonAsync<JsonElement>("/api/status");
    var cpuCount = status.GetProperty("hardware").GetProperty("logicalProcessorCount").GetInt32();
    var memMb = status.GetProperty("hardware").GetProperty("availableMemoryMb").GetInt64();
    var coreOnline = status.GetProperty("coreOnline").GetBoolean();

    var ok = coreOnline && cpuCount >= 1 && memMb > 0;
    return (ok, ok ? "" : $"coreOnline={coreOnline} cpuCount={cpuCount} memMb={memMb}");
}

/// <summary>
/// Found on a real user's machine, not in this Linux dev environment: `dotnet build`
/// alone left wwwroot entirely missing from the output directory (it
/// only gets copied to a PUBLISH output, or resolved via a static-web-
/// assets manifest that direct DLL execution doesn't reliably use) — the
/// server ran and answered the API fine, but every static file 404'd,
/// including the index page itself. Fixed with an explicit
/// CopyToOutputDirectory item in the csproj; this test is the coverage
/// gap that let it through in the first place — the whole earlier test
/// suite only ever exercised /api/* routes, never GET / itself.
/// </summary>
async Task<(bool, string)> TestIndexPageIsActuallyServed(HttpClient http)
{
    var response = await http.GetAsync("/");
    var body = await response.Content.ReadAsStringAsync();

    var ok = response.IsSuccessStatusCode && body.Contains("<html") && body.Contains("AUREN");
    return (ok, ok ? "" : $"statusCode={(int)response.StatusCode} bodyStartsWith={body[..Math.Min(80, body.Length)]}");
}

/// <summary>
/// This test exists because a past bug (wwwroot not served at all — see
/// TestIndexPageIsActuallyServed's own doc comment above) already cost
/// real time once; a new static file silently 404ing, or the page
/// linking it in the wrong order relative to style.css, is exactly the
/// same class of regression. Never delete this test when touching the
/// UI.
/// </summary>
async Task<(bool, string)> TestTokensCssIsServedAndReferencedBeforeStyleCss(HttpClient http)
{
    var tokensResponse = await http.GetAsync("/tokens.css");
    var tokensBody = await tokensResponse.Content.ReadAsStringAsync();

    var indexBody = await (await http.GetAsync("/")).Content.ReadAsStringAsync();
    var tokensRefIndex = indexBody.IndexOf("tokens.css", StringComparison.Ordinal);
    var styleRefIndex = indexBody.IndexOf("style.css", StringComparison.Ordinal);

    var ok = tokensResponse.IsSuccessStatusCode
        && tokensBody.Contains("--accent:") && tokensBody.Contains("prefers-color-scheme: dark")
        && tokensRefIndex >= 0 && styleRefIndex >= 0 && tokensRefIndex < styleRefIndex;

    return (ok, ok ? "" :
        $"tokensStatusCode={(int)tokensResponse.StatusCode} tokensRefIndex={tokensRefIndex} styleRefIndex={styleRefIndex}");
}

async Task<(bool, string)> TestAdaptiveHomeDetectsFreshState(HttpClient http)
{
    // Must run before any test writes the welcome-note file — a fresh
    // onboarding-state directory (deleted at the top of this run) means
    // the file genuinely doesn't exist yet.
    var current = await http.GetFromJsonAsync<JsonElement>("/api/onboarding/current?correlationId=adaptive-home-check");
    var exists = current.GetProperty("exists").GetBoolean();
    var ok = !exists;
    return (ok, ok ? "" : $"exists={exists} (expected false on a fresh onboarding-state)");
}

async Task<(bool, string)> TestFullOnboardingFlow(HttpClient http)
{
    var p1 = await (await http.PostAsJsonAsync("/api/onboarding/preview", new { content = "Bienvenue dans AUREN !", correlationId = "flow-1" })).Content.ReadFromJsonAsync<JsonElement>();
    var e1 = await (await http.PostAsJsonAsync("/api/onboarding/execute", new { content = "Bienvenue dans AUREN !", previousHash = (string?)null, correlationId = "flow-1" })).Content.ReadFromJsonAsync<JsonElement>();

    var previousHash = p1.GetProperty("previousHash").GetString();
    var p2 = await (await http.PostAsJsonAsync("/api/onboarding/preview", new { content = "Bienvenue dans AUREN, Zoé !", correlationId = "flow-2" })).Content.ReadFromJsonAsync<JsonElement>();
    var hash2 = p2.GetProperty("previousHash").GetString();
    var e2 = await (await http.PostAsJsonAsync("/api/onboarding/execute", new { content = "Bienvenue dans AUREN, Zoé !", previousHash = hash2, correlationId = "flow-2" })).Content.ReadFromJsonAsync<JsonElement>();

    var current1 = await http.GetFromJsonAsync<JsonElement>("/api/onboarding/current?correlationId=flow-check1");
    var undo = await (await http.PostAsJsonAsync("/api/onboarding/undo", new { correlationId = "flow-3" })).Content.ReadFromJsonAsync<JsonElement>();
    var current2 = await http.GetFromJsonAsync<JsonElement>("/api/onboarding/current?correlationId=flow-check2");

    var ok = e1.GetProperty("success").GetBoolean()
        && e2.GetProperty("success").GetBoolean()
        && current1.GetProperty("content").GetString() == "Bienvenue dans AUREN, Zoé !"
        && undo.GetProperty("success").GetBoolean()
        && undo.GetProperty("restoredContent").GetString() == "Bienvenue dans AUREN !"
        && current2.GetProperty("content").GetString() == "Bienvenue dans AUREN !";

    return (ok, ok ? "" :
        $"e1={e1} e2={e2} current1={current1.GetProperty("content")} undo={undo} current2={current2.GetProperty("content")}");
}

async Task<(bool, string)> TestNewFileRaceIsRefused(HttpClient http)
{
    // Fresh file identity for this test: undo back to nothing isn't
    // possible, so this test relies on running after TestFullOnboardingFlow
    // has already created the file — it exercises the OTHER race (someone
    // creating a file a stale "new file" preview didn't know about) using
    // a preview taken NOW (which will see the EXISTING file, so this test
    // instead directly simulates the scenario via a null-hash execute
    // against a file that's already known to exist).
    var staleExecute = await (await http.PostAsJsonAsync("/api/onboarding/execute", new { content = "Should be refused", previousHash = (string?)null, correlationId = "race-new" })).Content.ReadFromJsonAsync<JsonElement>();
    var currentAfter = await http.GetFromJsonAsync<JsonElement>("/api/onboarding/current?correlationId=race-new-check");

    var ok = !staleExecute.GetProperty("success").GetBoolean()
        && staleExecute.GetProperty("error").GetString() == "file_created_since_preview"
        && currentAfter.GetProperty("content").GetString() != "Should be refused";

    return (ok, ok ? "" : $"staleExecute={staleExecute} currentAfter={currentAfter}");
}

async Task<(bool, string)> TestModifiedFileRaceIsRefused(HttpClient http)
{
    var preview = await (await http.PostAsJsonAsync("/api/onboarding/preview", new { content = "My edit based on a preview", correlationId = "race-mod-1" })).Content.ReadFromJsonAsync<JsonElement>();
    var previewHash = preview.GetProperty("previousHash").GetString();

    // Someone else changes the file after this preview was taken.
    await http.PostAsJsonAsync("/api/onboarding/execute", new { content = "Changed by someone else", previousHash = previewHash, correlationId = "race-mod-2" });

    // The original client tries to apply its now-stale edit.
    var staleExecute = await (await http.PostAsJsonAsync("/api/onboarding/execute", new { content = "My edit based on a preview", previousHash = previewHash, correlationId = "race-mod-3" })).Content.ReadFromJsonAsync<JsonElement>();
    var currentAfter = await http.GetFromJsonAsync<JsonElement>("/api/onboarding/current?correlationId=race-mod-check");

    var ok = !staleExecute.GetProperty("success").GetBoolean()
        && staleExecute.GetProperty("error").GetString() == "modified_externally"
        && currentAfter.GetProperty("content").GetString() == "Changed by someone else";

    return (ok, ok ? "" : $"staleExecute={staleExecute} currentAfter={currentAfter}");
}

async Task<(bool, string)> TestSettingsKillSwitchTogglesRealState(HttpClient http)
{
    try
    {
        var before = await http.GetFromJsonAsync<JsonElement>("/api/settings");
        var beforeEngaged = before.GetProperty("killSwitchEngaged").GetBoolean();

        var engageResponse = await (await http.PostAsJsonAsync("/api/settings/killswitch",
            new { engage = true, reason = "automated test", correlationId = "settings-engage" })).Content.ReadFromJsonAsync<JsonElement>();

        var settingsAfterEngage = await http.GetFromJsonAsync<JsonElement>("/api/settings");
        var statusAfterEngage = await http.GetFromJsonAsync<JsonElement>("/api/status");

        var engagedCorrectly = engageResponse.GetProperty("killSwitchEngaged").GetBoolean()
            && settingsAfterEngage.GetProperty("killSwitchEngaged").GetBoolean()
            && settingsAfterEngage.GetProperty("engagedBy").GetString() == "UI"
            && settingsAfterEngage.GetProperty("reason").GetString() == "automated test"
            // The real proof this isn't a settings-panel-only flag: the
            // same KillSwitch instance /api/status independently queries
            // also reports engaged, live.
            && statusAfterEngage.GetProperty("killSwitchEngaged").GetBoolean();

        var resumeResponse = await (await http.PostAsJsonAsync("/api/settings/killswitch",
            new { engage = false, reason = (string?)null, correlationId = "settings-resume" })).Content.ReadFromJsonAsync<JsonElement>();

        var settingsAfterResume = await http.GetFromJsonAsync<JsonElement>("/api/settings");
        var statusAfterResume = await http.GetFromJsonAsync<JsonElement>("/api/status");

        var resumedCorrectly = !resumeResponse.GetProperty("killSwitchEngaged").GetBoolean()
            && !settingsAfterResume.GetProperty("killSwitchEngaged").GetBoolean()
            && !statusAfterResume.GetProperty("killSwitchEngaged").GetBoolean();

        var ok = !beforeEngaged && engagedCorrectly && resumedCorrectly;
        return (ok, ok ? "" :
            $"beforeEngaged={beforeEngaged} settingsAfterEngage={settingsAfterEngage} statusAfterEngage={statusAfterEngage} settingsAfterResume={settingsAfterResume} statusAfterResume={statusAfterResume}");
    }
    finally
    {
        // Always leave the kill switch disengaged, even if an assertion
        // above threw or failed — this is the last test in the run, but a
        // manual re-run against a surviving process shouldn't inherit a
        // stuck-engaged state from a previous failed assertion.
        await http.PostAsJsonAsync("/api/settings/killswitch", new { engage = false, reason = (string?)null, correlationId = "settings-cleanup" });
    }
}
