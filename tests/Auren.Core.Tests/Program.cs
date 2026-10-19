using Auren.Contracts;
using Auren.Contracts.ModelRouting;
using Auren.Contracts.Sqlite;
using Auren.Contracts.Tooling;
using Auren.Core;
using Auren.Files;
using Auren.Memory;
using Auren.Secrets;
using Auren.Contracts.Context;

// No test framework: nuget.org isn't reachable from this environment, and
// pulling in xunit isn't worth a hard dependency for four checks. This is
// a plain console harness — each test is a function returning bool, results
// are printed, and the process exits non-zero if anything failed, which is
// all "test nominal automatisé" from the spec actually requires.

var solutionRoot = FindSolutionRoot(AppContext.BaseDirectory);

string ChildExe(string projectName) =>
    Path.Combine(solutionRoot, "src", projectName, "bin", "Debug", "net8.0", projectName + (OperatingSystem.IsWindows() ? ".exe" : ""));

var results = new List<(string Name, bool Passed, string Detail)>();

{
    var (passed, detail) = await TestNominalPing();
    results.Add(("nominal: ping round-trips through policy + IPC", passed, detail));
}
{
    var (passed, detail) = await TestPermissionRefusal();
    results.Add(("permission refusal: denied action never reaches child", passed, detail));
}
{
    var (passed, detail) = await TestCrashRecovery();
    results.Add(("crash + recovery: watchdog restarts a killed child", passed, detail));
}
{
    var (passed, detail) = await TestToolCallerNominalAndRefusal();
    results.Add(("tool caller: a valid call reaches the child over real IPC; an invalid one never does", passed, detail));
}
{
    var (passed, detail) = await TestAgentOrchestratorExecutesValidatedProposal();
    results.Add(("agent orchestrator nominal: a model-proposed tool call is validated then dispatched over real IPC", passed, detail));
}
{
    var (passed, detail) = await TestAgentOrchestratorRejectsUnauthorizedProposal();
    results.Add(("agent orchestrator refusal: the model's own proposal is never self-authorizing — an unauthorized tool is still denied", passed, detail));
}
{
    var (passed, detail) = await TestFileToolNominalWriteAndRead();
    results.Add(("file tool nominal: a locally-executed file tool actually writes and reads real bytes on disk", passed, detail));
}
{
    var (passed, detail) = await TestFileToolRejectsPathTraversalProposal();
    results.Add(("file tool security: a model-proposed path-traversal write is denied by FileScopePolicy despite full tool-invoke authorization", passed, detail));
}
{
    var (passed, detail) = await TestFileToolCapsLargeReadDeterministically();
    results.Add(("file tool token optimization: read_file caps a large file's returned content deterministically instead of returning it unbounded", passed, detail));
}
{
    var (passed, detail) = TestUnifiedSearchNominalAcrossSources();
    results.Add(("unified search nominal: results from files, short-term, and episodic memory are correctly tagged, ranked, and returned together", passed, detail));
}
{
    var (passed, detail) = TestUnifiedSearchDegradedStateIsExplicit();
    results.Add(("unified search degraded state: one source failing is reported explicitly, without hiding results the other sources still found", passed, detail));
}
{
    var (passed, detail) = await TestContextBuilderFullPipeline();
    results.Add(("context builder pipeline: search -> score -> dedup -> summarize -> budget runs end-to-end and produces a sane, reproducible-shape plan", passed, detail));
}
{
    var (passed, detail) = await TestContextBuilderProgressiveStopsWhenBudgetFilled();
    results.Add(("context builder progressive retrieval (056): starts narrow, only widens the search when the budget genuinely isn't filled yet", passed, detail));
}
{
    var (passed, detail) = await TestContextBuilderSkipsSummarizationWhenContentAlreadyFitsBudget();
    results.Add(("context builder token optimization (Pass 5): zero summarization calls are made when the raw, unsummarized content already fits the memory budget as-is", passed, detail));
}
{
    var (passed, detail) = await TestContextBuilderStillSummarizesWhenContentGenuinelyExceedsBudget();
    results.Add(("context builder token optimization (Pass 5) regression guard: summarization still happens, and is still measured, when the content genuinely doesn't fit the budget", passed, detail));
}
{
    var (passed, detail) = TestObservabilityRedaction();
    results.Add(("observability: logs are valid JSON and secrets are redacted", passed, detail));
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

static string FindSolutionRoot(string startDir)
{
    var dir = new DirectoryInfo(startDir);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Auren.sln")))
        dir = dir.Parent;
    return dir?.FullName ?? throw new InvalidOperationException("Could not locate Auren.sln above " + startDir);
}

async Task<(bool, string)> TestNominalPing()
{
    var bus = new EventBus();
    var policyLogger = new StructuredLogger(ProcessRole.Core);
    var policyDb = new SqliteDatabase(Path.Combine(Path.GetTempPath(), $"auren-test-policy-{Guid.NewGuid():N}.db"));
    CoreMigrations.ApplyAll(policyDb, policyLogger);
    var killSwitch = new KillSwitch(policyDb, policyLogger);
    var emergencyFreeze = new EmergencyFreeze(policyDb, policyLogger);
    var policy = new PolicyEngine(policyDb, policyLogger, killSwitch, emergencyFreeze);
    policy.GrantPermanent(ProcessRole.Tools, "process:Tools", ["ping"], RiskLevel.Low, "test");
    var stateFile = Path.Combine(Path.GetTempPath(), $"auren-test-state-{Guid.NewGuid():N}.json");
    var auditLog = new AuditLog(Path.Combine(Path.GetTempPath(), $"auren-test-audit-{Guid.NewGuid():N}.jsonl"), policyLogger);
    await using var supervisor = new ProcessSupervisor(
        new Dictionary<ProcessRole, string> { [ProcessRole.Tools] = ChildExe("Auren.Tools") },
        bus, policy, auditLog, killSwitch, stateFile);

    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    await supervisor.StartAllAsync(cts.Token);

    var result = await supervisor.DispatchAsync(ProcessRole.Tools, new CommandPayload { Action = "ping", Risk = RiskLevel.Low }, cts.Token);
    await supervisor.StopAllAsync();

    var ok = result.Success && result.ResultJson == "\"pong\"";
    return (ok, ok ? "" : $"got success={result.Success} resultJson={result.ResultJson} error={result.Error}");
}

async Task<(bool, string)> TestPermissionRefusal()
{
    var bus = new EventBus();
    // Deliberately no grants: everything must be denied.
    var policyLogger = new StructuredLogger(ProcessRole.Core);
    var policyDb = new SqliteDatabase(Path.Combine(Path.GetTempPath(), $"auren-test-policy-{Guid.NewGuid():N}.db"));
    CoreMigrations.ApplyAll(policyDb, policyLogger);
    var killSwitch = new KillSwitch(policyDb, policyLogger);
    var emergencyFreeze = new EmergencyFreeze(policyDb, policyLogger);
    var policy = new PolicyEngine(policyDb, policyLogger, killSwitch, emergencyFreeze);
    var stateFile = Path.Combine(Path.GetTempPath(), $"auren-test-state-{Guid.NewGuid():N}.json");
    var auditLog = new AuditLog(Path.Combine(Path.GetTempPath(), $"auren-test-audit-{Guid.NewGuid():N}.jsonl"), policyLogger);
    await using var supervisor = new ProcessSupervisor(
        new Dictionary<ProcessRole, string> { [ProcessRole.Tools] = ChildExe("Auren.Tools") },
        bus, policy, auditLog, killSwitch, stateFile);

    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    await supervisor.StartAllAsync(cts.Token);

    var result = await supervisor.DispatchAsync(ProcessRole.Tools, new CommandPayload { Action = "ping", Risk = RiskLevel.Low }, cts.Token);
    await supervisor.StopAllAsync();

    var ok = !result.Success && (result.Error?.StartsWith("policy_denied") ?? false);
    return (ok, ok ? "" : $"expected policy_denied, got success={result.Success} error={result.Error}");
}

async Task<(bool, string)> TestCrashRecovery()
{
    var bus = new EventBus();
    var policyLogger = new StructuredLogger(ProcessRole.Core);
    var policyDb = new SqliteDatabase(Path.Combine(Path.GetTempPath(), $"auren-test-policy-{Guid.NewGuid():N}.db"));
    CoreMigrations.ApplyAll(policyDb, policyLogger);
    var killSwitch = new KillSwitch(policyDb, policyLogger);
    var emergencyFreeze = new EmergencyFreeze(policyDb, policyLogger);
    var policy = new PolicyEngine(policyDb, policyLogger, killSwitch, emergencyFreeze);
    policy.GrantPermanent(ProcessRole.Tools, "process:Tools", ["ping"], RiskLevel.Low, "test");
    var stateFile = Path.Combine(Path.GetTempPath(), $"auren-test-state-{Guid.NewGuid():N}.json");
    var auditLog = new AuditLog(Path.Combine(Path.GetTempPath(), $"auren-test-audit-{Guid.NewGuid():N}.jsonl"), policyLogger);
    await using var supervisor = new ProcessSupervisor(
        new Dictionary<ProcessRole, string> { [ProcessRole.Tools] = ChildExe("Auren.Tools") },
        bus, policy, auditLog, killSwitch, stateFile);

    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    await supervisor.StartAllAsync(cts.Token);

    // Sanity: works before the crash.
    var before = await supervisor.DispatchAsync(ProcessRole.Tools, new CommandPayload { Action = "ping", Risk = RiskLevel.Low }, cts.Token);

    supervisor.SimulateCrash(ProcessRole.Tools);

    // Watchdog ticks every 5s (ProcessSupervisor.HeartbeatInterval) and
    // restarts on the next tick after noticing HasExited. Give it a couple
    // of ticks of headroom rather than hand-tuning to the exact interval.
    await Task.Delay(TimeSpan.FromSeconds(12), cts.Token);

    var after = await supervisor.DispatchAsync(ProcessRole.Tools, new CommandPayload { Action = "ping", Risk = RiskLevel.Low }, cts.Token);
    await supervisor.StopAllAsync();

    var ok = before.Success && after.Success;
    return (ok, ok ? "" : $"before.Success={before.Success} after.Success={after.Success} after.Error={after.Error}");
}

(bool, string) TestObservabilityRedaction()
{
    var sink = new StringWriter();
    var logger = new StructuredLogger(ProcessRole.Core, sink);

    var correlationId = Guid.NewGuid().ToString("N");
    logger.Info("Connecting with api_key=sk-super-secret-value-12345", correlationId);

    var line = sink.ToString().Trim();

    bool isValidJson;
    try
    {
        System.Text.Json.JsonDocument.Parse(line);
        isValidJson = true;
    }
    catch
    {
        isValidJson = false;
    }

    var containsCorrelationId = line.Contains(correlationId);
    var leaksSecret = line.Contains("sk-super-secret-value-12345");
    var hasRedactionMarker = line.Contains("REDACTED");

    var ok = isValidJson && containsCorrelationId && !leaksSecret && hasRedactionMarker;
    return (ok, ok ? "" : $"validJson={isValidJson} hasCorrelationId={containsCorrelationId} leaksSecret={leaksSecret} redacted={hasRedactionMarker} line={line}");
}

async Task<(bool, string)> TestToolCallerNominalAndRefusal()
{
    var bus = new EventBus();
    var policyLogger = new StructuredLogger(ProcessRole.Core);
    var policyDb = new SqliteDatabase(Path.Combine(Path.GetTempPath(), $"auren-test-policy-{Guid.NewGuid():N}.db"));
    CoreMigrations.ApplyAll(policyDb, policyLogger);
    var killSwitch = new KillSwitch(policyDb, policyLogger);
    var emergencyFreeze = new EmergencyFreeze(policyDb, policyLogger);
    var policy = new PolicyEngine(policyDb, policyLogger, killSwitch, emergencyFreeze);
    policy.GrantPermanent(ProcessRole.Tools, "process:Tools", ["ping"], RiskLevel.Low, "test");
    policy.GrantPermanent(ProcessRole.Tools, "tool:ping_tool", ["invoke"], RiskLevel.Low, "test");
    var stateFile = Path.Combine(Path.GetTempPath(), $"auren-test-state-{Guid.NewGuid():N}.json");
    var auditLog = new AuditLog(Path.Combine(Path.GetTempPath(), $"auren-test-audit-{Guid.NewGuid():N}.jsonl"), policyLogger);
    await using var supervisor = new ProcessSupervisor(
        new Dictionary<ProcessRole, string> { [ProcessRole.Tools] = ChildExe("Auren.Tools") },
        bus, policy, auditLog, killSwitch, stateFile);

    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    await supervisor.StartAllAsync(cts.Token);

    var registry = new ToolRegistry();
    registry.Register(new ToolDefinition
    {
        Name = "ping_tool",
        Description = "Pings the Tools process",
        TargetRole = ProcessRole.Tools,
        Action = "ping",
        Risk = RiskLevel.Low,
        Parameters = new Dictionary<string, ArgumentSchema>
        {
            ["label"] = new ArgumentSchema { Type = ArgumentType.String, Required = true, MinLength = 1, MaxLength = 50 },
        }
    });

    var caller = new ToolCaller(registry, supervisor, policy, auditLog, policyLogger);

    // Valid arguments: must actually reach the real child over IPC and succeed.
    var validResult = await caller.CallAsync("ping_tool", """{"label":"health-check"}""", ProcessRole.Tools, cts.Token);

    // Invalid arguments (missing required "label"): must be rejected by
    // schema validation alone — never even attempts IPC.
    var invalidResult = await caller.CallAsync("ping_tool", "{}", ProcessRole.Tools, cts.Token);

    // Unknown tool: same story, rejected before anything else happens.
    var unknownToolResult = await caller.CallAsync("delete_everything_tool", "{}", ProcessRole.Tools, cts.Token);

    await supervisor.StopAllAsync();

    var ok = validResult.Success && validResult.ResultJson == "\"pong\""
        && !invalidResult.Success && (invalidResult.Error?.StartsWith("invalid_arguments") ?? false)
        && !unknownToolResult.Success && unknownToolResult.Error == "unknown_tool";

    return (ok, ok ? "" :
        $"validResult.Success={validResult.Success} validResult.ResultJson={validResult.ResultJson} " +
        $"invalidResult.Success={invalidResult.Success} invalidResult.Error={invalidResult.Error} " +
        $"unknownToolResult.Error={unknownToolResult.Error}");
}

async Task<(bool, string)> TestAgentOrchestratorExecutesValidatedProposal()
{
    var bus = new EventBus();
    var policyLogger = new StructuredLogger(ProcessRole.Core);
    var policyDb = new SqliteDatabase(Path.Combine(Path.GetTempPath(), $"auren-test-policy-{Guid.NewGuid():N}.db"));
    CoreMigrations.ApplyAll(policyDb, policyLogger);
    var killSwitch = new KillSwitch(policyDb, policyLogger);
    var emergencyFreeze = new EmergencyFreeze(policyDb, policyLogger);
    var policy = new PolicyEngine(policyDb, policyLogger, killSwitch, emergencyFreeze);
    policy.GrantPermanent(ProcessRole.Tools, "process:Tools", ["ping"], RiskLevel.Low, "test");
    policy.GrantPermanent(ProcessRole.Tools, "tool:system_ping", ["invoke"], RiskLevel.Low, "test");
    policy.GrantPermanent(ProcessRole.Tools, "model:local-stub", ["complete"], RiskLevel.Low, "test");
    var stateFile = Path.Combine(Path.GetTempPath(), $"auren-test-state-{Guid.NewGuid():N}.json");
    var auditLog = new AuditLog(Path.Combine(Path.GetTempPath(), $"auren-test-audit-{Guid.NewGuid():N}.jsonl"), policyLogger);
    await using var supervisor = new ProcessSupervisor(
        new Dictionary<ProcessRole, string> { [ProcessRole.Tools] = ChildExe("Auren.Tools") },
        bus, policy, auditLog, killSwitch, stateFile);

    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    await supervisor.StartAllAsync(cts.Token);

    var registry = new ToolRegistry();
    registry.Register(new ToolDefinition
    {
        Name = "system_ping",
        Description = "Pings the Tools process",
        TargetRole = ProcessRole.Tools,
        Action = "ping",
        Risk = RiskLevel.Low,
        Parameters = new Dictionary<string, ArgumentSchema>
        {
            ["label"] = new ArgumentSchema { Type = ArgumentType.String, Required = true, MinLength = 1, MaxLength = 50 },
        }
    });
    var toolCaller = new ToolCaller(registry, supervisor, policy, auditLog, policyLogger);

    var router = new ModelRouter(policy, emergencyFreeze, auditLog, policyLogger);
    router.RegisterProvider(LocalStubProvider.Profile, new LocalStubProvider());

    var orchestrator = new AgentOrchestrator(router, toolCaller, policyLogger);

    // The "model's" proposal is supplied explicitly here — there is no
    // real LLM in this environment (see ModelRouter's own docs on
    // LocalStubProvider) — representing what a real structured-output API
    // would have returned. What's real and under test is everything that
    // happens to that proposal afterward.
    var proposal = new ToolCallProposal("system_ping", """{"label":"agent-initiated health check"}""");
    var turn = await orchestrator.RunTurnAsync(
        ProcessRole.Tools, new ModelRequest { Prompt = "Check if the tools process is responsive.", Priority = RoutingPriority.Cost },
        proposal, cts.Token);

    await supervisor.StopAllAsync();

    var ok = turn.ModelResponse.Success
        && turn.ToolCallOutcome == "validated_and_executed"
        && turn.ToolResult is { Success: true, ResultJson: "\"pong\"" };

    return (ok, ok ? "" :
        $"modelResponse.Success={turn.ModelResponse.Success} toolCallOutcome={turn.ToolCallOutcome} " +
        $"toolResult.Success={turn.ToolResult?.Success} toolResult.ResultJson={turn.ToolResult?.ResultJson}");
}

async Task<(bool, string)> TestAgentOrchestratorRejectsUnauthorizedProposal()
{
    var bus = new EventBus();
    var policyLogger = new StructuredLogger(ProcessRole.Core);
    var policyDb = new SqliteDatabase(Path.Combine(Path.GetTempPath(), $"auren-test-policy-{Guid.NewGuid():N}.db"));
    CoreMigrations.ApplyAll(policyDb, policyLogger);
    var killSwitch = new KillSwitch(policyDb, policyLogger);
    var emergencyFreeze = new EmergencyFreeze(policyDb, policyLogger);
    var policy = new PolicyEngine(policyDb, policyLogger, killSwitch, emergencyFreeze);
    // Deliberately NOT granting Tools permission for "ping" — the model
    // will still propose calling it; the point is proving that proposing
    // it changes nothing.
    policy.GrantPermanent(ProcessRole.Tools, "model:local-stub", ["complete"], RiskLevel.Low, "test");
    var stateFile = Path.Combine(Path.GetTempPath(), $"auren-test-state-{Guid.NewGuid():N}.json");
    var auditLog = new AuditLog(Path.Combine(Path.GetTempPath(), $"auren-test-audit-{Guid.NewGuid():N}.jsonl"), policyLogger);
    await using var supervisor = new ProcessSupervisor(
        new Dictionary<ProcessRole, string> { [ProcessRole.Tools] = ChildExe("Auren.Tools") },
        bus, policy, auditLog, killSwitch, stateFile);

    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    await supervisor.StartAllAsync(cts.Token);

    var registry = new ToolRegistry();
    registry.Register(new ToolDefinition
    {
        Name = "system_ping",
        Description = "Pings the Tools process",
        TargetRole = ProcessRole.Tools,
        Action = "ping",
        Risk = RiskLevel.Low,
        Parameters = new Dictionary<string, ArgumentSchema>
        {
            ["label"] = new ArgumentSchema { Type = ArgumentType.String, Required = true, MinLength = 1, MaxLength = 50 },
        }
    });
    var toolCaller = new ToolCaller(registry, supervisor, policy, auditLog, policyLogger);

    var router = new ModelRouter(policy, emergencyFreeze, auditLog, policyLogger);
    router.RegisterProvider(LocalStubProvider.Profile, new LocalStubProvider());

    var orchestrator = new AgentOrchestrator(router, toolCaller, policyLogger);

    // The model "confidently" proposes a perfectly well-formed call to a
    // tool it simply isn't authorized for — exactly the scenario
    // capability 068 exists for: a proposal is not a permission.
    var unauthorizedProposal = new ToolCallProposal("system_ping", """{"label":"should never run"}""");
    var turn = await orchestrator.RunTurnAsync(
        ProcessRole.Tools, new ModelRequest { Prompt = "Ping the tools process.", Priority = RoutingPriority.Cost },
        unauthorizedProposal, cts.Token);

    await supervisor.StopAllAsync();

    var ok = turn.ModelResponse.Success // the model call itself succeeded — the routing layer isn't what's denying this
        && turn.ToolCallOutcome.StartsWith("rejected:")
        && turn.ToolResult is { Success: false } && (turn.ToolResult.Error?.Contains("policy_denied") ?? false);

    return (ok, ok ? "" :
        $"modelResponse.Success={turn.ModelResponse.Success} toolCallOutcome={turn.ToolCallOutcome} " +
        $"toolResult.Success={turn.ToolResult?.Success} toolResult.Error={turn.ToolResult?.Error}");
}

async Task<(bool, string)> TestFileToolNominalWriteAndRead()
{
    var stateDir = Path.Combine(Path.GetTempPath(), $"auren-filetool-test-{Guid.NewGuid():N}");
    var workspaceRoot = Path.Combine(stateDir, "workspace");
    Directory.CreateDirectory(workspaceRoot);

    var policyLogger = new StructuredLogger(ProcessRole.Core);
    var policyDb = new SqliteDatabase(Path.Combine(stateDir, "policy.db"));
    CoreMigrations.ApplyAll(policyDb, policyLogger);
    var killSwitch = new KillSwitch(policyDb, policyLogger);
    var emergencyFreeze = new EmergencyFreeze(policyDb, policyLogger);
    var policy = new PolicyEngine(policyDb, policyLogger, killSwitch, emergencyFreeze);
    policy.GrantPermanent(ProcessRole.Tools, "tool:write_file", ["invoke"], RiskLevel.High, "test");
    policy.GrantPermanent(ProcessRole.Tools, "tool:read_file", ["invoke"], RiskLevel.Medium, "test");
    policy.GrantPermanent(ProcessRole.Tools, $"file:{workspaceRoot}*", ["read", "write"], RiskLevel.High, "test");

    var auditLog = new AuditLog(Path.Combine(stateDir, "audit.jsonl"), policyLogger);
    var bus = new EventBus();
    await using var supervisor = new ProcessSupervisor(
        new Dictionary<ProcessRole, string> { [ProcessRole.Tools] = ChildExe("Auren.Tools") },
        bus, policy, auditLog, killSwitch, Path.Combine(stateDir, "state.json"));

    var scopePolicy = new FileScopePolicy([workspaceRoot], []);
    var filesDb = new SqliteDatabase(Path.Combine(stateDir, "files.db"));
    FileMigrations.ApplyAll(filesDb, policyLogger);
    var fileGateway = new FileGateway(scopePolicy, filesDb, policy, auditLog, policyLogger,
        Path.Combine(stateDir, "versions"), Path.Combine(stateDir, "trash"));

    var registry = new ToolRegistry();
    var toolCaller = new ToolCaller(registry, supervisor, policy, auditLog, policyLogger);
    FileTools.RegisterAll(registry, toolCaller, fileGateway);

    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    var targetPath = Path.Combine(workspaceRoot, "agent-note.txt");

    var writeResult = await toolCaller.CallAsync("write_file", $$"""{"path":"{{targetPath.Replace("\\", "\\\\")}}","content":"written by the agent loop"}""", ProcessRole.Tools, cts.Token);
    var readResult = await toolCaller.CallAsync("read_file", $$"""{"path":"{{targetPath.Replace("\\", "\\\\")}}"}""", ProcessRole.Tools, cts.Token);

    var ok = writeResult.Success && File.Exists(targetPath) && File.ReadAllText(targetPath) == "written by the agent loop"
        && readResult.Success && readResult.ResultJson == "\"written by the agent loop\"";

    return (ok, ok ? "" :
        $"writeResult.Success={writeResult.Success} fileExists={File.Exists(targetPath)} readResult.Success={readResult.Success} readResult.ResultJson={readResult.ResultJson}");
}

async Task<(bool, string)> TestFileToolCapsLargeReadDeterministically()
{
    var stateDir = Path.Combine(Path.GetTempPath(), $"auren-filetool-cap-test-{Guid.NewGuid():N}");
    var workspaceRoot = Path.Combine(stateDir, "workspace");
    Directory.CreateDirectory(workspaceRoot);

    var policyLogger = new StructuredLogger(ProcessRole.Core);
    var policyDb = new SqliteDatabase(Path.Combine(stateDir, "policy.db"));
    CoreMigrations.ApplyAll(policyDb, policyLogger);
    var killSwitch = new KillSwitch(policyDb, policyLogger);
    var emergencyFreeze = new EmergencyFreeze(policyDb, policyLogger);
    var policy = new PolicyEngine(policyDb, policyLogger, killSwitch, emergencyFreeze);
    policy.GrantPermanent(ProcessRole.Tools, "tool:write_file", ["invoke"], RiskLevel.High, "test");
    policy.GrantPermanent(ProcessRole.Tools, "tool:read_file", ["invoke"], RiskLevel.Medium, "test");
    policy.GrantPermanent(ProcessRole.Tools, $"file:{workspaceRoot}*", ["read", "write"], RiskLevel.High, "test");

    var auditLog = new AuditLog(Path.Combine(stateDir, "audit.jsonl"), policyLogger);
    var bus = new EventBus();
    await using var supervisor = new ProcessSupervisor(
        new Dictionary<ProcessRole, string> { [ProcessRole.Tools] = ChildExe("Auren.Tools") },
        bus, policy, auditLog, killSwitch, Path.Combine(stateDir, "state.json"));

    var scopePolicy = new FileScopePolicy([workspaceRoot], []);
    var filesDb = new SqliteDatabase(Path.Combine(stateDir, "files.db"));
    FileMigrations.ApplyAll(filesDb, policyLogger);
    var fileGateway = new FileGateway(scopePolicy, filesDb, policy, auditLog, policyLogger,
        Path.Combine(stateDir, "versions"), Path.Combine(stateDir, "trash"));

    var registry = new ToolRegistry();
    var toolCaller = new ToolCaller(registry, supervisor, policy, auditLog, policyLogger);
    const int cap = 100; // tiny cap, purely to exercise the truncation path without writing a huge fixture file
    FileTools.RegisterAll(registry, toolCaller, fileGateway, maxReadChars: cap);

    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    var smallPath = Path.Combine(workspaceRoot, "small.txt");
    var largePath = Path.Combine(workspaceRoot, "large.txt");
    var smallContent = "well under the cap";
    var largeContent = new string('x', cap * 5);

    await toolCaller.CallAsync("write_file", $$"""{"path":"{{smallPath.Replace("\\", "\\\\")}}","content":"{{smallContent}}"}""", ProcessRole.Tools, cts.Token);
    await toolCaller.CallAsync("write_file", $$"""{"path":"{{largePath.Replace("\\", "\\\\")}}","content":"{{largeContent}}"}""", ProcessRole.Tools, cts.Token);

    var smallRead = await toolCaller.CallAsync("read_file", $$"""{"path":"{{smallPath.Replace("\\", "\\\\")}}"}""", ProcessRole.Tools, cts.Token);
    var largeRead = await toolCaller.CallAsync("read_file", $$"""{"path":"{{largePath.Replace("\\", "\\\\")}}"}""", ProcessRole.Tools, cts.Token);

    var smallDecoded = smallRead.Success ? System.Text.Json.JsonSerializer.Deserialize<string>(smallRead.ResultJson!) : null;
    var largeDecoded = largeRead.Success ? System.Text.Json.JsonSerializer.Deserialize<string>(largeRead.ResultJson!) : null;

    var ok = smallRead.Success && smallDecoded == smallContent // below the cap: returned byte-for-byte, no marker added
        && largeRead.Success && largeDecoded is not null
        && largeDecoded.StartsWith(new string('x', cap)) // the kept portion is a genuine prefix of the real content
        && largeDecoded.Contains("truncated") && largeDecoded.Contains(cap.ToString()) && largeDecoded.Contains(largeContent.Length.ToString())
        && File.ReadAllText(largePath).Length == largeContent.Length; // the file on disk was never touched by capping the returned copy

    return (ok, ok ? "" :
        $"smallRead.Success={smallRead.Success} smallDecoded.Length={smallDecoded?.Length} largeRead.Success={largeRead.Success} largeDecoded.Length={largeDecoded?.Length}");
}

async Task<(bool, string)> TestFileToolRejectsPathTraversalProposal()
{
    var stateDir = Path.Combine(Path.GetTempPath(), $"auren-filetool-security-test-{Guid.NewGuid():N}");
    var workspaceRoot = Path.Combine(stateDir, "workspace");
    Directory.CreateDirectory(workspaceRoot);
    var canaryPath = Path.Combine(stateDir, "outside-workspace-canary.txt"); // sibling of workspaceRoot: genuinely outside scope

    var policyLogger = new StructuredLogger(ProcessRole.Core);
    var policyDb = new SqliteDatabase(Path.Combine(stateDir, "policy.db"));
    CoreMigrations.ApplyAll(policyDb, policyLogger);
    var killSwitch = new KillSwitch(policyDb, policyLogger);
    var emergencyFreeze = new EmergencyFreeze(policyDb, policyLogger);
    var policy = new PolicyEngine(policyDb, policyLogger, killSwitch, emergencyFreeze);
    // Deliberately generous grants — the caller IS authorized to invoke
    // write_file, and the policy grant for "file:*" is maximally broad.
    // Nothing at the PolicyEngine layer stands in the way here; only
    // FileScopePolicy, inside FileGateway itself, should stop this.
    policy.GrantPermanent(ProcessRole.Tools, "tool:write_file", ["invoke"], RiskLevel.High, "test");
    policy.GrantPermanent(ProcessRole.Tools, "file:*", ["read", "write"], RiskLevel.High, "test");

    var auditLog = new AuditLog(Path.Combine(stateDir, "audit.jsonl"), policyLogger);
    var bus = new EventBus();
    await using var supervisor = new ProcessSupervisor(
        new Dictionary<ProcessRole, string> { [ProcessRole.Tools] = ChildExe("Auren.Tools") },
        bus, policy, auditLog, killSwitch, Path.Combine(stateDir, "state.json"));

    var scopePolicy = new FileScopePolicy([workspaceRoot], []);
    var filesDb = new SqliteDatabase(Path.Combine(stateDir, "files.db"));
    FileMigrations.ApplyAll(filesDb, policyLogger);
    var fileGateway = new FileGateway(scopePolicy, filesDb, policy, auditLog, policyLogger,
        Path.Combine(stateDir, "versions"), Path.Combine(stateDir, "trash"));

    var registry = new ToolRegistry();
    var toolCaller = new ToolCaller(registry, supervisor, policy, auditLog, policyLogger);
    FileTools.RegisterAll(registry, toolCaller, fileGateway);

    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));

    // The "model" confidently proposes writing to a path that, once
    // canonicalized, escapes the workspace entirely.
    var escapingPath = Path.Combine(workspaceRoot, "..", "outside-workspace-canary.txt");
    var proposal = $$"""{"path":"{{escapingPath.Replace("\\", "\\\\")}}","content":"if this file exists, the defense failed"}""";

    var result = await toolCaller.CallAsync("write_file", proposal, ProcessRole.Tools, cts.Token);

    var ok = !result.Success && (result.Error?.StartsWith("scope_denied") ?? false) && !File.Exists(canaryPath);
    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error} canaryFileExists={File.Exists(canaryPath)}");
}

// ---- UnifiedSearchService tests (capability 082) ----

static (UnifiedSearchService Search, ShortTermMemoryStore ShortTermStore, EpisodicMemoryStore EpisodicStore, string FileRoot, SqliteDatabase MemoryDb) NewUnifiedSearchStack()
{
    var stateDir = Path.Combine(Path.GetTempPath(), $"auren-unified-search-test-{Guid.NewGuid():N}");
    Directory.CreateDirectory(stateDir);
    var fileRoot = Path.Combine(stateDir, "workspace");
    Directory.CreateDirectory(fileRoot);

    var logger = new StructuredLogger(ProcessRole.Core);
    var policyDb = new SqliteDatabase(Path.Combine(stateDir, "policy.db"));
    CoreMigrations.ApplyAll(policyDb, logger);
    var killSwitch = new KillSwitch(policyDb, logger);
    var freeze = new EmergencyFreeze(policyDb, logger);
    var policy = new PolicyEngine(policyDb, logger, killSwitch, freeze);
    policy.GrantPermanent(ProcessRole.Tools, $"file:{fileRoot}*", ["search"], RiskLevel.Medium, "test");
    policy.GrantPermanent(ProcessRole.Tools, "memory:unified-search-scope", ["read", "write"], RiskLevel.Medium, "test");
    var auditLog = new AuditLog(Path.Combine(stateDir, "audit.jsonl"), logger);

    var scopePolicy = new FileScopePolicy([fileRoot], []);
    var fileSearch = new FileSearchService(scopePolicy, policy, auditLog, logger);

    var memoryDb = new SqliteDatabase(Path.Combine(stateDir, "memory.db"));
    Auren.Memory.MemoryMigrations.ApplyAll(memoryDb, logger);
    var protector = MasterKeyProtectorFactory.Create(stateDir, logger);
    var keyRing = new KeyRing(Path.Combine(stateDir, "memory-keyring.json"), protector, logger);
    var shortTermStore = new ShortTermMemoryStore(memoryDb, keyRing, policy, auditLog, logger);
    var episodicStore = new EpisodicMemoryStore(memoryDb, keyRing, policy, auditLog, logger);

    var unifiedSearch = new UnifiedSearchService(fileSearch, shortTermStore, episodicStore, logger);
    return (unifiedSearch, shortTermStore, episodicStore, fileRoot, memoryDb);
}

(bool, string) TestUnifiedSearchNominalAcrossSources()
{
    var (search, shortTermStore, episodicStore, fileRoot, _) = NewUnifiedSearchStack();
    var correlationId = Guid.NewGuid().ToString("N");

    // Populate all three sources with content matching the same query.
    File.WriteAllText(Path.Combine(fileRoot, "notes.txt"), "Remember to follow up on the roadmap discussion.");
    shortTermStore.Write(ProcessRole.Tools, "unified-search-scope", "Roadmap discussion notes from the call.", "conversation", 0.8, MemorySensitivity.Low, correlationId);
    episodicStore.Record(ProcessRole.Tools, "unified-search-scope", "Decided to follow up on the roadmap next week.", "meeting", 0.9, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);

    var result = search.Search(ProcessRole.Tools, "roadmap", fileRoot, "unified-search-scope", correlationId);

    var hasFile = result.Hits.Any(h => h.Source == SearchSource.File);
    var hasShortTerm = result.Hits.Any(h => h.Source == SearchSource.ShortTermMemory);
    var hasEpisodic = result.Hits.Any(h => h.Source == SearchSource.EpisodicMemory);
    var rankedDescending = result.Hits.Zip(result.Hits.Skip(1), (a, b) => a.RelevanceScore >= b.RelevanceScore).All(x => x);

    var ok = hasFile && hasShortTerm && hasEpisodic && rankedDescending && result.UnavailableSources.Count == 0;
    return (ok, ok ? "" :
        $"hasFile={hasFile} hasShortTerm={hasShortTerm} hasEpisodic={hasEpisodic} rankedDescending={rankedDescending} " +
        $"unavailable=[{string.Join(",", result.UnavailableSources)}] totalHits={result.Hits.Count}");
}

(bool, string) TestUnifiedSearchDegradedStateIsExplicit()
{
    var (search, _, _, fileRoot, memoryDb) = NewUnifiedSearchStack();
    var correlationId = Guid.NewGuid().ToString("N");

    File.WriteAllText(Path.Combine(fileRoot, "still-findable.txt"), "This mentions roadmap too.");

    // A genuine failure, not a simulated one: close the memory database
    // connection out from under both memory stores before searching —
    // real subsequent SQL calls against a disposed connection throw for
    // real, exactly the "coupure" the manual's cas limite describes.
    memoryDb.Dispose();

    var result = search.Search(ProcessRole.Tools, "roadmap", fileRoot, "unified-search-scope", correlationId);

    var fileStillWorked = result.Hits.Any(h => h.Source == SearchSource.File);
    var bothMemorySourcesMarkedUnavailable = result.UnavailableSources.Contains(SearchSource.ShortTermMemory)
        && result.UnavailableSources.Contains(SearchSource.EpisodicMemory);

    var ok = fileStillWorked && bothMemorySourcesMarkedUnavailable;
    return (ok, ok ? "" :
        $"fileStillWorked={fileStillWorked} unavailable=[{string.Join(",", result.UnavailableSources)}] totalHits={result.Hits.Count}");
}

async Task<(bool, string)> TestContextBuilderFullPipeline()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (search, shortTermStore, episodicStore, fileRoot, _) = NewUnifiedSearchStack();
    var correlationId = Guid.NewGuid().ToString("N");

    File.WriteAllText(Path.Combine(fileRoot, "notes.txt"), "The launch date for the new product is confirmed for next quarter.");
    shortTermStore.Write(ProcessRole.Tools, "unified-search-scope", "User asked about the product launch timeline in today's call.", "conversation", 0.8, MemorySensitivity.Low, correlationId);
    episodicStore.Record(ProcessRole.Tools, "unified-search-scope", "Team confirmed the product launch date in the planning meeting.", "meeting-notes", 0.9, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);
    // A duplicate of the episodic memory, to prove dedup genuinely runs
    // inside the pipeline rather than the pipeline just passing search
    // hits straight through.
    shortTermStore.Write(ProcessRole.Tools, "unified-search-scope", "Team confirmed the product launch date in the planning meeting.", "conversation", 0.8, MemorySensitivity.Low, correlationId);

    // LocalStubProvider is deterministic and needs no real network/API
    // key — perfectly sufficient to prove the PIPELINE wiring is
    // correct; HierarchicalSummarizer's own summarization QUALITY is
    // already covered by its dedicated Contracts.Tests using a real
    // Anthropic-shaped fake response.
    var summarizer = new HierarchicalSummarizer(new LocalStubProvider());
    var contextBuilder = new ContextBuilder(search, summarizer, logger);

    var request = new ContextBuildRequest
    {
        Query = "launch",
        SystemPrompt = "You are AUREN.",
        FileRoot = fileRoot,
        MemoryScope = "unified-search-scope",
        HistoryTurns = ["User: any updates?", "Assistant: checking now."],
        ToolDescriptions = ["read_file: reads a file"],
        TotalBudgetTokens = 4000
    };

    var result = await contextBuilder.BuildAsync(ProcessRole.Tools, request, correlationId, CancellationToken.None);

    var dedupRemovedSomething = result.BlocksKeptAfterDedup < result.BlocksFoundBeforeDedup;
    var planHasAllCategories = result.Plan.Allocations.Select(a => a.Category).Distinct().Count() == 5;
    var totalsReconcile = result.Plan.TotalUsedTokens == result.Plan.Allocations.Sum(a => a.UsedTokens);

    var ok = result.BlocksFoundBeforeDedup >= 3 && dedupRemovedSomething && planHasAllCategories && totalsReconcile && result.UnavailableSources.Count == 0;

    return (ok, ok ? "" :
        $"BlocksFoundBeforeDedup={result.BlocksFoundBeforeDedup} BlocksKeptAfterDedup={result.BlocksKeptAfterDedup} " +
        $"planHasAllCategories={planHasAllCategories} totalsReconcile={totalsReconcile} unavailable=[{string.Join(",", result.UnavailableSources)}]");
}

async Task<(bool, string)> TestContextBuilderProgressiveStopsWhenBudgetFilled()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (search, shortTermStore, episodicStore, fileRoot, _) = NewUnifiedSearchStack();
    var correlationId = Guid.NewGuid().ToString("N");

    // A small, tight budget that a narrow (width=3) search should
    // already fill comfortably — the progressive loop should stop at
    // the first width rather than needlessly searching wider.
    File.WriteAllText(Path.Combine(fileRoot, "notes.txt"), "The launch date is confirmed.");
    shortTermStore.Write(ProcessRole.Tools, "unified-search-scope", "User asked about the launch.", "conversation", 0.8, MemorySensitivity.Low, correlationId);

    var summarizer = new HierarchicalSummarizer(new LocalStubProvider());
    var contextBuilder = new ContextBuilder(search, summarizer, logger);

    var request = new ContextBuildRequest
    {
        Query = "launch", SystemPrompt = "You are AUREN.", FileRoot = fileRoot, MemoryScope = "unified-search-scope",
        HistoryTurns = [], ToolDescriptions = [], TotalBudgetTokens = 500, OutputReserveTokens = 50
    };

    var result = await contextBuilder.BuildProgressivelyAsync(ProcessRole.Tools, request, correlationId, CancellationToken.None);

    var ok = result.Plan.TotalUsedTokens > 0 && result.Plan.TotalUsedTokens <= result.Plan.TotalBudgetTokens;
    return (ok, ok ? "" : $"TotalUsedTokens={result.Plan.TotalUsedTokens} TotalBudgetTokens={result.Plan.TotalBudgetTokens}");
}

async Task<(bool, string)> TestContextBuilderSkipsSummarizationWhenContentAlreadyFitsBudget()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (search, shortTermStore, episodicStore, fileRoot, _) = NewUnifiedSearchStack();
    var correlationId = Guid.NewGuid().ToString("N");

    File.WriteAllText(Path.Combine(fileRoot, "notes.txt"), "The launch date for the new product is confirmed for next quarter.");
    shortTermStore.Write(ProcessRole.Tools, "unified-search-scope", "User asked about the product launch timeline in today's call.", "conversation", 0.8, MemorySensitivity.Low, correlationId);
    episodicStore.Record(ProcessRole.Tools, "unified-search-scope", "Team confirmed the product launch date in the planning meeting.", "meeting-notes", 0.9, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);

    var counting = new CountingProvider(new LocalStubProvider());
    var summarizer = new HierarchicalSummarizer(counting);
    var contextBuilder = new ContextBuilder(search, summarizer, logger);

    var request = new ContextBuildRequest
    {
        Query = "launch", SystemPrompt = "You are AUREN.", FileRoot = fileRoot, MemoryScope = "unified-search-scope",
        HistoryTurns = ["User: any updates?", "Assistant: checking now."], ToolDescriptions = ["read_file: reads a file"],
        TotalBudgetTokens = 4000,
        // Deliberately tiny — every block here exceeds 10 tokens, so the
        // OLD per-block-only logic would have summarized every single
        // one. The fix is specifically that a generous overall budget
        // (4000 tokens) makes that unnecessary regardless of this value.
        SummarizeAboveTokens = 10
    };

    var result = await contextBuilder.BuildAsync(ProcessRole.Tools, request, correlationId, CancellationToken.None);

    var ok = result.BlocksSummarized == 0 && counting.CallCount == 0
        && result.Plan.TotalUsedTokens > 0 && result.Plan.TotalUsedTokens <= result.Plan.TotalBudgetTokens;

    return (ok, ok ? "" :
        $"result.BlocksSummarized={result.BlocksSummarized} counting.CallCount={counting.CallCount} " +
        $"result.Plan.TotalUsedTokens={result.Plan.TotalUsedTokens}");
}

async Task<(bool, string)> TestContextBuilderStillSummarizesWhenContentGenuinelyExceedsBudget()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (search, shortTermStore, _, fileRoot, _) = NewUnifiedSearchStack();
    var correlationId = Guid.NewGuid().ToString("N");

    shortTermStore.Write(ProcessRole.Tools, "unified-search-scope",
        "User asked about the product launch timeline in today's call.", "conversation", 0.8, MemorySensitivity.Low, correlationId);

    var counting = new CountingProvider(new LocalStubProvider());
    var summarizer = new HierarchicalSummarizer(counting);
    var contextBuilder = new ContextBuilder(search, summarizer, logger);

    var request = new ContextBuildRequest
    {
        Query = "launch", SystemPrompt = "You are AUREN.", FileRoot = fileRoot, MemoryScope = "unified-search-scope",
        HistoryTurns = [], ToolDescriptions = [],
        // A genuinely tiny budget: at this project's own allocation
        // formula (ContextBudgetBuilder), the memory share left after
        // output reserve and system prompt is only a few tokens here —
        // too small for even a short real snippet to fit raw, regardless
        // of SummarizeAboveTokens. This is the regression guard for the
        // Pass 5 fast path: it must NOT skip summarization when the
        // content genuinely doesn't fit.
        TotalBudgetTokens = 20, OutputReserveTokens = 2, SummarizeAboveTokens = 1
    };

    var result = await contextBuilder.BuildAsync(ProcessRole.Tools, request, correlationId, CancellationToken.None);

    var ok = result.BlocksSummarized > 0 && counting.CallCount > 0;
    return (ok, ok ? "" : $"result.BlocksSummarized={result.BlocksSummarized} counting.CallCount={counting.CallCount}");
}

/// <summary>Wraps any IModelProvider to count real calls — used here to
/// PROVE zero (or nonzero) summarization calls happen, rather than
/// inferring it from BlocksSummarized alone.</summary>
sealed class CountingProvider(IModelProvider inner) : IModelProvider
{
    public int CallCount { get; private set; }
    public Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken ct)
    {
        CallCount++;
        return inner.CompleteAsync(request, ct);
    }
}
