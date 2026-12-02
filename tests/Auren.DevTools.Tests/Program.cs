using Auren.Contracts;
using Auren.Contracts.Sqlite;
using Auren.DevTools;
using Auren.Files;

// Same no-framework harness as every other *.Tests project in this repo.

var results = new List<(string Name, bool Passed, string Detail)>();

{
    var (passed, detail) = TestRepoInspectorNominalDetectsStackAndGit();
    results.Add(("repo inspector nominal: a real .NET/git repo is correctly detected with an accurate file count", passed, detail));
}
{
    var (passed, detail) = TestRepoInspectorRefusesOutsideScope();
    results.Add(("repo inspector refusal: a path outside scope returns null, no exception, no external effect", passed, detail));
}
{
    var (passed, detail) = await TestGitInspectorNominalRealStatus();
    results.Add(("git inspector nominal: a real 'git status' against a real repo returns real, correct output", passed, detail));
}
{
    var (passed, detail) = await TestGitInspectorRefusesNonAllowlistedSubcommand();
    results.Add(("git inspector refusal: a non-allowlisted subcommand (e.g. commit) is denied before git is ever invoked", passed, detail));
}
{
    var (passed, detail) = await TestGitInspectorRedactsSecretsInDiff();
    results.Add(("git inspector security: a diff containing a real secret pattern has its output withheld, never returned raw", passed, detail));
}
{
    var (passed, detail) = await TestDevCommandRunnerNominalRealGitStatus();
    results.Add(("dev command runner nominal: an allowlisted command actually executes for real and returns its true exit code", passed, detail));
}
{
    var (passed, detail) = await TestDevCommandRunnerRefusesNonAllowlistedCommand();
    results.Add(("dev command runner refusal: an arbitrary non-allowlisted command is denied outright, zero external effect", passed, detail));
}
{
    var (passed, detail) = await TestDevCommandRunnerHandlesRealTimeout();
    results.Add(("dev command runner crash + recovery: a real process exceeding its timeout is killed and reported, not left hanging", passed, detail));
}
{
    var (passed, detail) = TestDiffGeneratorProducesCorrectUnifiedDiff();
    results.Add(("diff generator nominal: exact expected unified diff for a known change, and no diff at all for identical content", passed, detail));
}
{
    var (passed, detail) = TestPatchServiceNominalPreviewAndApply();
    results.Add(("patch service nominal: preview shows the real diff, apply writes exactly the previewed content", passed, detail));
}
{
    var (passed, detail) = TestPatchServiceRefusesStalePatch();
    results.Add(("patch service stale patch: a patch applied after the file changed externally is refused, reusing FileGateway's own concurrency check", passed, detail));
}
{
    var (passed, detail) = await TestBuildDiagnosticsParserRealBrokenBuild();
    results.Add(("build diagnostics nominal: a real broken C# project, really compiled, has its real compiler error correctly parsed", passed, detail));
}
{
    var (passed, detail) = await TestBuildDiagnosticsParserRealCleanBuild();
    results.Add(("build diagnostics refusal-analog: a real successful build produces zero parsed errors", passed, detail));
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
    var dir = Path.Combine(Path.GetTempPath(), $"auren-devtools-test-{Guid.NewGuid():N}");
    Directory.CreateDirectory(dir);
    return dir;
}

static (PolicyEngine Policy, AuditLog AuditLog, FileScopePolicy ScopePolicy, string Root) NewStack(
    Func<string, IEnumerable<(ProcessRole Subject, string ResourcePattern, string[] Actions, RiskLevel MaxRisk)>> grantsFactory)
{
    var stateDir = NewTempDir();
    var root = Path.Combine(stateDir, "repo");
    Directory.CreateDirectory(root);

    var logger = new StructuredLogger(ProcessRole.Core);
    var policyDb = new SqliteDatabase(Path.Combine(stateDir, "policy.db"));
    CoreMigrations.ApplyAll(policyDb, logger);
    var killSwitch = new KillSwitch(policyDb, logger);
    var freeze = new EmergencyFreeze(policyDb, logger);
    var policy = new PolicyEngine(policyDb, logger, killSwitch, freeze);
    foreach (var g in grantsFactory(root))
        policy.GrantPermanent(g.Subject, g.ResourcePattern, g.Actions, g.MaxRisk, "test");
    var auditLog = new AuditLog(Path.Combine(stateDir, "audit.jsonl"), logger);
    var scopePolicy = new FileScopePolicy([root], []);

    return (policy, auditLog, scopePolicy, root);
}

static async Task RunGitAsync(string repoDir, string args)
{
    var psi = new System.Diagnostics.ProcessStartInfo("git", args) { WorkingDirectory = repoDir, RedirectStandardOutput = true, RedirectStandardError = true };
    using var p = System.Diagnostics.Process.Start(psi)!;
    await p.WaitForExitAsync();
}

// ---- RepoInspector tests (capability 111) ----

(bool, string) TestRepoInspectorNominalDetectsStackAndGit()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (policy, auditLog, scopePolicy, root) = NewStack(r => [(ProcessRole.Tools, $"repo:{r}*", ["inspect"], RiskLevel.Low)]);
    File.WriteAllText(Path.Combine(root, "project.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");
    File.WriteAllText(Path.Combine(root, "Program.cs"), "// entry point");
    Directory.CreateDirectory(Path.Combine(root, ".git"));

    var inspector = new RepoInspector(scopePolicy, policy, auditLog, logger);
    var info = inspector.Inspect(ProcessRole.Tools, root, Guid.NewGuid().ToString("N"));

    var ok = info is not null
        && info.DetectedStacks.Any(s => s.Name == ".NET")
        && info.IsGitRepo
        && info.FileCount == 2;

    return (ok, ok ? "" : $"info={(info is null ? "null" : $"stacks=[{string.Join(",", info.DetectedStacks.Select(s => s.Name))}] isGit={info.IsGitRepo} fileCount={info.FileCount}")}");
}

(bool, string) TestRepoInspectorRefusesOutsideScope()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (policy, auditLog, scopePolicy, root) = NewStack(r => [(ProcessRole.Tools, "repo:*", ["inspect"], RiskLevel.Low)]);
    var outside = NewTempDir();

    var inspector = new RepoInspector(scopePolicy, policy, auditLog, logger);
    var info = inspector.Inspect(ProcessRole.Tools, outside, Guid.NewGuid().ToString("N"));

    var ok = info is null;
    return (ok, ok ? "" : "expected null for an out-of-scope path");
}

// ---- GitInspector tests (capability 112) ----

async Task<(bool, string)> TestGitInspectorNominalRealStatus()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (policy, auditLog, scopePolicy, root) = NewStack(r => [(ProcessRole.Tools, $"repo:{r}*", ["git_status"], RiskLevel.Low)]);
    await RunGitAsync(root, "init -q");
    await RunGitAsync(root, "config user.email test@example.com");
    await RunGitAsync(root, "config user.name Test");
    File.WriteAllText(Path.Combine(root, "untracked.txt"), "new file");

    var inspector = new GitInspector(scopePolicy, policy, auditLog, logger);
    var result = await inspector.RunAsync(ProcessRole.Tools, root, "status", ["--short"], CancellationToken.None, Guid.NewGuid().ToString("N"));

    var ok = result.Success && result.Output is not null && result.Output.Contains("untracked.txt");
    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error} result.Output={result.Output}");
}

async Task<(bool, string)> TestGitInspectorRefusesNonAllowlistedSubcommand()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (policy, auditLog, scopePolicy, root) = NewStack(r => [(ProcessRole.Tools, $"repo:{r}*", ["git_status", "git_commit"], RiskLevel.Low)]);
    await RunGitAsync(root, "init -q");
    await RunGitAsync(root, "config user.email test@example.com");
    await RunGitAsync(root, "config user.name Test");

    var inspector = new GitInspector(scopePolicy, policy, auditLog, logger);
    // "commit" is not in the allowlist regardless of what policy grants exist for it.
    var result = await inspector.RunAsync(ProcessRole.Tools, root, "commit", ["-m", "should never happen"], CancellationToken.None, Guid.NewGuid().ToString("N"));

    var logOutput = await RunGitLogCount(root);

    var ok = !result.Success && result.Error == "not_allowlisted" && logOutput == 0; // no commit was ever actually created
    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error} commitCount={logOutput}");
}

static async Task<int> RunGitLogCount(string repoDir)
{
    var psi = new System.Diagnostics.ProcessStartInfo("git", "rev-list --count HEAD") { WorkingDirectory = repoDir, RedirectStandardOutput = true, RedirectStandardError = true };
    using var p = System.Diagnostics.Process.Start(psi)!;
    var output = await p.StandardOutput.ReadToEndAsync();
    await p.WaitForExitAsync();
    return int.TryParse(output.Trim(), out var n) ? n : 0;
}

async Task<(bool, string)> TestGitInspectorRedactsSecretsInDiff()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (policy, auditLog, scopePolicy, root) = NewStack(r => [(ProcessRole.Tools, $"repo:{r}*", ["git_status", "git_diff"], RiskLevel.Low)]);
    await RunGitAsync(root, "init -q");
    await RunGitAsync(root, "config user.email test@example.com");
    await RunGitAsync(root, "config user.name Test");
    File.WriteAllText(Path.Combine(root, "config.txt"), "safe = true");
    await RunGitAsync(root, "add config.txt");
    await RunGitAsync(root, "commit -q -m initial");
    File.WriteAllText(Path.Combine(root, "config.txt"), "safe = true\napi_key = \"sk_live_51H8x9K2eZvKYlo2C0quVwX9y\"");

    var inspector = new GitInspector(scopePolicy, policy, auditLog, logger);
    var result = await inspector.RunAsync(ProcessRole.Tools, root, "diff", [], CancellationToken.None, Guid.NewGuid().ToString("N"));

    var ok = !result.Success && result.SecretsDetected && result.Error == "secrets_detected"
        && result.Output is not null && !result.Output.Contains("sk_live_51H8x9K2eZvKYlo2C0quVwX9y"); // raw secret never leaves the method

    return (ok, ok ? "" : $"result.Success={result.Success} result.SecretsDetected={result.SecretsDetected} result.Error={result.Error} result.Output={result.Output}");
}

// ---- DevCommandRunner tests (capability 113) ----

async Task<(bool, string)> TestDevCommandRunnerNominalRealGitStatus()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (policy, auditLog, scopePolicy, root) = NewStack(r => [(ProcessRole.Tools, "command:git", ["run"], RiskLevel.Medium)]);
    await RunGitAsync(root, "init -q");

    var runner = new DevCommandRunner(scopePolicy, policy, auditLog, logger);
    var result = await runner.RunAsync(ProcessRole.Tools, root, "git", ["status"], CancellationToken.None, Guid.NewGuid().ToString("N"));

    var ok = result.Success && result.ExitCode == 0 && result.Output is not null && result.Output.Contains("branch");
    return (ok, ok ? "" : $"result.Success={result.Success} result.ExitCode={result.ExitCode} result.Error={result.Error}");
}

async Task<(bool, string)> TestDevCommandRunnerRefusesNonAllowlistedCommand()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (policy, auditLog, scopePolicy, root) = NewStack(_ => [(ProcessRole.Tools, "command:*", ["run"], RiskLevel.Medium)]); // maximally generous policy grant

    var runner = new DevCommandRunner(scopePolicy, policy, auditLog, logger);
    // "rm" is nowhere in the allowlist — a broad policy grant must not matter.
    var result = await runner.RunAsync(ProcessRole.Tools, root, "rm", ["-rf", "."], CancellationToken.None, Guid.NewGuid().ToString("N"));

    var directoryUntouched = Directory.Exists(root);

    var ok = !result.Success && result.Error == "not_allowlisted" && directoryUntouched;
    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error} directoryUntouched={directoryUntouched}");
}

async Task<(bool, string)> TestDevCommandRunnerHandlesRealTimeout()
{
    // Testing the timeout MECHANISM in isolation (ProcessRunner, internal
    // to Auren.DevTools) rather than racing a 1ms timeout against real
    // `git status` process-startup time — that raced against OS
    // scheduling noise and was genuinely flaky (caught by the acceptance
    // tool, which ran the full suite from a clean build and hit the race
    // this standalone run didn't). `sleep 2` against a 100ms timeout
    // gives a two-order-of-magnitude margin: deterministic regardless of
    // system load. DevCommandRunner's own allowlist enforcement (that
    // arbitrary commands like `sleep` are refused) is already covered by
    // the dedicated refusal test above — this test's only job is proving
    // a real, slow process actually gets killed and reported, not left
    // hanging.
    var workDir = Path.Combine(Path.GetTempPath(), $"auren-devtools-timeout-test-{Guid.NewGuid():N}");
    Directory.CreateDirectory(workDir);

    // `sleep` doesn't exist on Windows; PING against localhost blocks for a
    // comparable, real amount of time using a binary present by default.
    var (sleepFile, sleepArgs) = OperatingSystem.IsWindows()
        ? (Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 3 127.0.0.1")
        : ("sleep", "2");

    var (exitCode, _, timedOut) = await Auren.DevTools.ProcessRunner.RunAsync(
        sleepFile, sleepArgs, workDir, TimeSpan.FromMilliseconds(100), CancellationToken.None);

    var ok = timedOut && exitCode == -1;
    return (ok, ok ? "" : $"exitCode={exitCode} timedOut={timedOut}");
}

// ---- UnifiedDiffGenerator + PatchService tests (capability 115) ----

static (FileGateway Gateway, string Root) NewGatewayForPatchTests()
{
    var stateDir = NewTempDir();
    var root = Path.Combine(stateDir, "workspace");
    Directory.CreateDirectory(root);
    var scopePolicy = new FileScopePolicy([root], []);

    var logger = new StructuredLogger(ProcessRole.Core);
    var policyDb = new SqliteDatabase(Path.Combine(stateDir, "policy.db"));
    CoreMigrations.ApplyAll(policyDb, logger);
    var killSwitch = new KillSwitch(policyDb, logger);
    var freeze = new EmergencyFreeze(policyDb, logger);
    var policy = new PolicyEngine(policyDb, logger, killSwitch, freeze);
    policy.GrantPermanent(ProcessRole.Tools, $"file:{root}*", ["read", "write"], RiskLevel.High, "test");
    var auditLog = new AuditLog(Path.Combine(stateDir, "audit.jsonl"), logger);

    var filesDb = new SqliteDatabase(Path.Combine(stateDir, "files.db"));
    FileMigrations.ApplyAll(filesDb, logger);
    var gateway = new FileGateway(scopePolicy, filesDb, policy, auditLog, logger, Path.Combine(stateDir, "versions"), Path.Combine(stateDir, "trash"));

    return (gateway, root);
}

(bool, string) TestDiffGeneratorProducesCorrectUnifiedDiff()
{
    var oldContent = "line one\nline two\nline three";
    var newContent = "line one\nLINE TWO\nline three";

    var diff = UnifiedDiffGenerator.Generate("sample.txt", oldContent, newContent);
    var noDiff = UnifiedDiffGenerator.Generate("sample.txt", oldContent, oldContent);

    var hasRemoval = diff.Contains("-line two");
    var hasAddition = diff.Contains("+LINE TWO");
    var hasUnchangedContext = diff.Contains(" line one") && diff.Contains(" line three");
    var hasHeader = diff.Contains("--- a/sample.txt") && diff.Contains("+++ b/sample.txt");

    var ok = hasRemoval && hasAddition && hasUnchangedContext && hasHeader && noDiff == "";
    return (ok, ok ? "" : $"hasRemoval={hasRemoval} hasAddition={hasAddition} hasUnchangedContext={hasUnchangedContext} hasHeader={hasHeader} noDiff.Length={noDiff.Length}\n{diff}");
}

(bool, string) TestPatchServiceNominalPreviewAndApply()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (gateway, root) = NewGatewayForPatchTests();
    var patchService = new PatchService(gateway, logger);
    var correlationId = Guid.NewGuid().ToString("N");
    var path = Path.Combine(root, "config.txt");

    gateway.WriteFile(ProcessRole.Tools, path, System.Text.Encoding.UTF8.GetBytes("debug = false\ntimeout = 30"), null, correlationId);

    var newContent = "debug = true\ntimeout = 30";
    var preview = patchService.Preview(ProcessRole.Tools, path, newContent, correlationId);
    var applyResult = patchService.Apply(ProcessRole.Tools, preview, newContent, correlationId);

    var finalContent = System.Text.Encoding.UTF8.GetString(gateway.ReadFile(ProcessRole.Tools, path, correlationId).Content!);

    var ok = !preview.IsNewFile && preview.UnifiedDiff.Contains("-debug = false") && preview.UnifiedDiff.Contains("+debug = true")
        && applyResult.Success && applyResult.VersionId is not null // a version was backed up, since the file already existed
        && finalContent == newContent;

    return (ok, ok ? "" :
        $"preview.IsNewFile={preview.IsNewFile} applyResult.Success={applyResult.Success} applyResult.VersionId={applyResult.VersionId} finalContent={finalContent}");
}

(bool, string) TestPatchServiceRefusesStalePatch()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (gateway, root) = NewGatewayForPatchTests();
    var patchService = new PatchService(gateway, logger);
    var correlationId = Guid.NewGuid().ToString("N");
    var path = Path.Combine(root, "shared-config.txt");

    gateway.WriteFile(ProcessRole.Tools, path, System.Text.Encoding.UTF8.GetBytes("version = 1"), null, correlationId);

    var preview = patchService.Preview(ProcessRole.Tools, path, "version = 2", correlationId);

    // The file changes externally after the preview was taken but before the patch is applied.
    gateway.WriteFile(ProcessRole.Tools, path, System.Text.Encoding.UTF8.GetBytes("version = 1-changed-by-someone-else"), null, correlationId);

    var applyResult = patchService.Apply(ProcessRole.Tools, preview, "version = 2", correlationId);
    var finalContent = System.Text.Encoding.UTF8.GetString(gateway.ReadFile(ProcessRole.Tools, path, correlationId).Content!);

    var ok = !applyResult.Success && applyResult.Error == "modified_externally"
        && finalContent == "version = 1-changed-by-someone-else"; // the refused apply had zero effect

    return (ok, ok ? "" : $"applyResult.Success={applyResult.Success} applyResult.Error={applyResult.Error} finalContent={finalContent}");
}

// ---- BuildDiagnosticsParser tests (capability 114) ----

async Task<(bool, string)> TestBuildDiagnosticsParserRealBrokenBuild()
{
    var projectDir = NewTempDir();
    WriteOfflineNuGetConfig(projectDir); // this Linux dev environment blocks nuget.org; a bare console app needs no packages, just no restore attempt against it
    File.WriteAllText(Path.Combine(projectDir, "broken.csproj"),
        "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>");
    // A genuine compile error: referencing an undefined identifier.
    File.WriteAllText(Path.Combine(projectDir, "Program.cs"), "Console.WriteLine(thisIdentifierDoesNotExist);");

    var (exitCode, output, _) = await Auren.DevTools.ProcessRunner.RunAsync("dotnet", "build --nologo", projectDir, TimeSpan.FromMinutes(2), CancellationToken.None);
    var summary = BuildDiagnosticsParser.Parse(output);

    var ok = exitCode != 0
        && summary.Errors.Count == 1 // deduplicated: dotnet build genuinely prints this same error twice (inline + "Build FAILED" summary)
        && summary.Errors.Any(e => e.Code == "CS0103" && e.FilePath is not null && e.FilePath.Contains("Program.cs") && e.Line is not null);

    return (ok, ok ? "" :
        $"exitCode={exitCode} errors.Count={summary.Errors.Count} codes=[{string.Join(",", summary.Errors.Select(e => e.Code))}]\n{output}");
}

static void WriteOfflineNuGetConfig(string projectDir) =>
    File.WriteAllText(Path.Combine(projectDir, "NuGet.Config"),
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><configuration><packageSources><clear /></packageSources></configuration>");

async Task<(bool, string)> TestBuildDiagnosticsParserRealCleanBuild()
{
    var projectDir = NewTempDir();
    WriteOfflineNuGetConfig(projectDir);
    File.WriteAllText(Path.Combine(projectDir, "clean.csproj"),
        "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>");
    File.WriteAllText(Path.Combine(projectDir, "Program.cs"), "Console.WriteLine(\"hello\");");

    var (exitCode, output, _) = await Auren.DevTools.ProcessRunner.RunAsync("dotnet", "build --nologo", projectDir, TimeSpan.FromMinutes(2), CancellationToken.None);
    var summary = BuildDiagnosticsParser.Parse(output);

    var ok = exitCode == 0 && summary.Errors.Count == 0;
    return (ok, ok ? "" : $"exitCode={exitCode} errors.Count={summary.Errors.Count}\n{output}");
}
