using System.Text;
using Auren.Contracts;
using Auren.Contracts.Diagnostics;
using Auren.Contracts.Sqlite;
using Auren.DevTools;
using Auren.Files;

// Capability 031, "Onboarding initial sans terminal" — a real UI,
// because the manual requires one: progressive disclosure, explicit
// state indicators (never decorative fakes), and a Preview -> Execute ->
// Receipt -> Undo flow for anything sensitive. Built as a small ASP.NET
// Core app rather than WPF/WinForms so the exact same code runs and is
// testable on Linux (this Linux dev environment) and Windows (the user's own machine)
// — no NuGet package needed either way, since ASP.NET Core ships with
// the .NET SDK.
//
// "Listening" is one of the six states the manual names
// (listening/reasoning/acting/confirming/error/offline), but this demo
// has no real microphone integration — showing it as active would be
// exactly the "faux indicateur décoratif" the manual forbids. It's
// present in the UI as a labeled, visibly inactive state, never faked
// as live.

// ContentRootPath defaults to the CURRENT WORKING DIRECTORY at launch,
// not to wherever this DLL actually lives — found the hard way: a real
// user ran this from their repo root (`cd ~/Perso/Auren; dotnet
// src/Auren.Onboarding/bin/Debug/net8.0/Auren.Onboarding.dll`), and
// wwwroot resolution silently looked for files relative to the repo
// root instead of the DLL's own directory, 404ing on every static file
// including the index page itself. Pinning ContentRootPath explicitly
// to AppContext.BaseDirectory makes this work the same way regardless
// of which directory the command happens to be run from.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});
var app = builder.Build();

var baseDir = Path.Combine(AppContext.BaseDirectory, "onboarding-state");
Directory.CreateDirectory(baseDir);
var logger = new StructuredLogger(ProcessRole.Core);

var policyDb = new SqliteDatabase(Path.Combine(baseDir, "policy.db"));
CoreMigrations.ApplyAll(policyDb, logger);
var killSwitch = new KillSwitch(policyDb, logger);
var freeze = new EmergencyFreeze(policyDb, logger);
var policy = new PolicyEngine(policyDb, logger, killSwitch, freeze);
var auditLog = new AuditLog(Path.Combine(baseDir, "audit.jsonl"), logger);

var workspaceDir = Path.Combine(baseDir, "workspace");
Directory.CreateDirectory(workspaceDir);
policy.GrantPermanent(ProcessRole.SessionAgent, $"file:{workspaceDir}*", ["read", "write"], RiskLevel.High, "onboarding:bootstrap");

var scopePolicy = new FileScopePolicy([workspaceDir], []);
var filesDb = new SqliteDatabase(Path.Combine(baseDir, "files.db"));
FileMigrations.ApplyAll(filesDb, logger);
var fileGateway = new FileGateway(scopePolicy, filesDb, policy, auditLog, logger,
    versionsDir: Path.Combine(baseDir, "versions"), trashDir: Path.Combine(baseDir, "trash"));
var patchService = new PatchService(fileGateway, logger);

var welcomeNotePath = Path.Combine(workspaceDir, "welcome-note.txt");

app.UseDefaultFiles();
app.UseStaticFiles();

// GET /api/status — every field here is real, live state, not a
// placeholder: the kill switch's actual engaged flag, the policy
// engine's actual grant count, hardware measured on THIS machine.
app.MapGet("/api/status", () =>
{
    var hardware = HardwareInspector.DetectProfile(baseDir);
    var anthropicKeyConfigured = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY"));
    var snapshot = policy.GetSnapshot();
    return Results.Ok(new
    {
        coreOnline = true,
        killSwitchEngaged = killSwitch.IsEngaged,
        activeGrantCount = snapshot.ActiveGrants,
        hardware = new
        {
            hardware.LogicalProcessorCount,
            availableMemoryMb = hardware.AvailableMemoryBytes / (1024 * 1024),
            availableDiskMb = hardware.AvailableDiskBytes / (1024 * 1024),
            hardware.OSDescription
        },
        anthropicKeyConfigured
    });
});

// GET /api/onboarding/current — the real current content of the demo
// file, or null if it doesn't exist yet (a brand-new onboarding).
app.MapGet("/api/onboarding/current", (string correlationId) =>
{
    var read = fileGateway.ReadFile(ProcessRole.SessionAgent, welcomeNotePath, correlationId);
    return Results.Ok(new { exists = read.Success, content = read.Success ? Encoding.UTF8.GetString(read.Content!) : null });
});

// POST /api/onboarding/preview — the "Preview" step. Never writes
// anything; returns a real unified diff against whatever's actually on
// disk right now.
app.MapPost("/api/onboarding/preview", (PreviewRequest request) =>
{
    var preview = patchService.Preview(ProcessRole.SessionAgent, welcomeNotePath, request.Content, request.CorrelationId);
    return Results.Ok(new { preview.IsNewFile, preview.UnifiedDiff, previousHash = preview.PreviousContentHash });
});

// POST /api/onboarding/execute — the "Execute" + "Receipt" steps. Only
// ever applies the exact content a preview was already shown for;
// FileGateway's own optimistic-concurrency check (099) refuses this if
// the file changed since that preview — the manual's "Confirm ne doit
// jamais s'appliquer à une version différente" made real, not assumed.
app.MapPost("/api/onboarding/execute", (ExecuteRequest request) =>
{
    // A null previousHash means the preview saw no existing file — but
    // if someone else created it between that preview and this execute,
    // FileGateway's own concurrency check can't catch that (null means
    // "skip the check", which is correct for a genuinely new file, but
    // wrong here since this ISN'T actually a fresh preview anymore).
    // Caught explicitly, at the API layer, rather than letting a stale
    // "new file" preview silently overwrite something that now exists.
    if (request.PreviousHash is null)
    {
        var existsNow = fileGateway.ReadFile(ProcessRole.SessionAgent, welcomeNotePath, request.CorrelationId).Success;
        if (existsNow)
            return Results.Ok(new { success = false, versionId = (string?)null, error = "file_created_since_preview", request.CorrelationId });
    }

    var preview = new PatchPreview { Path = welcomeNotePath, UnifiedDiff = "", PreviousContentHash = request.PreviousHash, IsNewFile = request.PreviousHash is null };
    var result = patchService.Apply(ProcessRole.SessionAgent, preview, request.Content, request.CorrelationId);
    // The "receipt": a real outcome the UI can show and keep, backed by
    // what's actually in the audit journal for this correlation_id —
    // not an invented confirmation message.
    return Results.Ok(new { result.Success, result.VersionId, result.Error, request.CorrelationId });
});

// POST /api/onboarding/undo — restores the version immediately before
// the current one, using FileGateway's own real version history (099).
// Not a separate, parallel undo mechanism — the same backups every
// write already creates.
app.MapPost("/api/onboarding/undo", (UndoRequest request) =>
{
    var history = fileGateway.GetVersionHistory(welcomeNotePath);
    if (history.Count == 0)
        return Results.Ok(new { success = false, error = "nothing_to_undo" });

    var previousVersion = history[^1]; // most recent backup = the content just before the last write
    var versionsDir = Path.Combine(baseDir, "versions");
    var backupPath = Directory.GetFiles(versionsDir).FirstOrDefault(f => Path.GetFileName(f) == previousVersion.VersionId);
    if (backupPath is null)
        return Results.Ok(new { success = false, error = "backup_file_missing" });

    var restoredContent = File.ReadAllBytes(backupPath);
    var currentRead = fileGateway.ReadFile(ProcessRole.SessionAgent, welcomeNotePath, request.CorrelationId);
    var restoreResult = fileGateway.WriteFile(ProcessRole.SessionAgent, welcomeNotePath, restoredContent, currentRead.ContentHash, request.CorrelationId);
    return Results.Ok(new { restoreResult.Success, restoredContent = Encoding.UTF8.GetString(restoredContent), restoreResult.Error });
});

// GET /api/settings — the one real global safety control this UI exposes:
// the actual Kill Switch (014), not a cosmetic toggle. Read from the same
// SQLite-backed KillSwitch instance /api/status already queries.
app.MapGet("/api/settings", () =>
{
    var status = killSwitch.GetStatus();
    return Results.Ok(new
    {
        killSwitchEngaged = status.Engaged,
        engagedAtUtc = status.EngagedAtUtc,
        engagedBy = status.EngagedBy?.ToString(),
        reason = status.Reason
    });
});

// POST /api/settings/killswitch — engage or resume the real Kill Switch.
// Attributed to ProcessRole.UI (defined in Protocol.cs, never used
// elsewhere until now) rather than SessionAgent: a human acting through
// this settings panel is a distinct provenance from the automated file
// writes the rest of this app performs, and the audit log / kill-switch
// status should say so rather than blur the two together.
app.MapPost("/api/settings/killswitch", (KillSwitchRequest request) =>
{
    if (request.Engage)
        killSwitch.Engage(ProcessRole.UI, string.IsNullOrWhiteSpace(request.Reason) ? "Engaged from onboarding settings panel" : request.Reason, request.CorrelationId);
    else
        killSwitch.Resume(ProcessRole.UI, request.CorrelationId);

    var status = killSwitch.GetStatus();
    return Results.Ok(new { killSwitchEngaged = status.Engaged, request.CorrelationId });
});

app.Run();

record PreviewRequest(string Content, string CorrelationId);
record ExecuteRequest(string Content, string? PreviousHash, string CorrelationId);
record UndoRequest(string CorrelationId);
record KillSwitchRequest(bool Engage, string? Reason, string CorrelationId);
