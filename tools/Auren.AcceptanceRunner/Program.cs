using System.Diagnostics;
using System.Text.Json;
using Auren.Contracts.Acceptance;
using Auren.Windows;

// Capability 030, "Tests d'acceptation et Definition of Done automatisée"
// — the orchestration half (see Auren.Contracts.Acceptance for the pure,
// unit-tested parsing logic this relies on). This is deliberately a
// standalone CLI tool rather than library code: "build everything, run
// every suite, report one verdict" is a dev/CI concern, not something
// any runtime component needs to call into.

var repoRoot = FindRepoRoot(AppContext.BaseDirectory) ?? FindRepoRoot(Directory.GetCurrentDirectory());
if (repoRoot is null)
{
    Console.Error.WriteLine("Could not locate Auren.sln from the executable or current directory.");
    return 2;
}

Console.WriteLine($"AUREN Definition of Done runner — repo root: {repoRoot}");
var correlationId = Guid.NewGuid().ToString("N");

var buildSw = Stopwatch.StartNew();
var buildResult = await RunProcessAsync("dotnet", "build", repoRoot, TimeSpan.FromMinutes(5));
buildSw.Stop();
Console.WriteLine($"Build: {(buildResult.ExitCode == 0 ? "OK" : "FAILED")} ({buildSw.Elapsed.TotalSeconds:F1}s)");

var suites = new List<SuiteResult>();

if (buildResult.ExitCode == 0)
{
    // No suite is ever attempted against a build that didn't succeed —
    // running tests against stale or partially-built DLLs would produce
    // a misleading verdict, arguably worse than no verdict at all.
    (string Name, string RelativePath)[] suiteDlls =
    [
        ("Auren.Core.Tests", "tests/Auren.Core.Tests/bin/Debug/net8.0/Auren.Core.Tests.dll"),
        ("Auren.Secrets.Tests", "tests/Auren.Secrets.Tests/bin/Debug/net8.0/Auren.Secrets.Tests.dll"),
        ("Auren.Contracts.Tests", "tests/Auren.Contracts.Tests/bin/Debug/net8.0/Auren.Contracts.Tests.dll"),
        ("Auren.Memory.Tests", "tests/Auren.Memory.Tests/bin/Debug/net8.0/Auren.Memory.Tests.dll"),
        ("Auren.Files.Tests", "tests/Auren.Files.Tests/bin/Debug/net8.0/Auren.Files.Tests.dll"),
        ("Auren.DevTools.Tests", "tests/Auren.DevTools.Tests/bin/Debug/net8.0/Auren.DevTools.Tests.dll"),
        ("Auren.Onboarding.Tests", "tests/Auren.Onboarding.Tests/bin/Debug/net8.0/Auren.Onboarding.Tests.dll"),
        ("Auren.EmailCalendar.Tests", "tests/Auren.EmailCalendar.Tests/bin/Debug/net8.0/Auren.EmailCalendar.Tests.dll"),
        ("Auren.Windows.Tests", "tests/Auren.Windows.Tests/bin/Debug/net8.0/Auren.Windows.Tests.dll"),
        ("Auren.Audio.Tests", "tests/Auren.Audio.Tests/bin/Debug/net8.0/Auren.Audio.Tests.dll"),
    ];

    foreach (var (name, relativePath) in suiteDlls)
    {
        var dllPath = Path.Combine(repoRoot, relativePath);
        Console.WriteLine($"Running {name}...");

        var sw = Stopwatch.StartNew();
        var result = await RunProcessAsync("dotnet", $"\"{dllPath}\"", repoRoot, TimeSpan.FromMinutes(3));
        sw.Stop();

        var suiteResult = AcceptanceReportParser.BuildSuiteResult(name, result.Stdout, result.ExitCode, sw.Elapsed, result.TimedOut);
        suites.Add(suiteResult);

        Console.WriteLine(
            $"  [{(suiteResult.Passed ? "PASS" : "FAIL")}] {name}: {suiteResult.TestsPassed}/{suiteResult.TestsTotal} tests, " +
            $"exit={suiteResult.ExitCode}, timedOut={suiteResult.TimedOut}, duration={suiteResult.Duration.TotalSeconds:F1}s");

        // A count alone does not say which test failed. Echo the failing
        // lines, or the end of the output when the suite died before its summary.
        if (!suiteResult.Passed)
        {
            var lines = result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var failed = lines.Where(l => l.StartsWith("[FAIL]", StringComparison.Ordinal)).ToArray();
            foreach (var line in failed.Length > 0 ? failed : lines.TakeLast(20).ToArray())
                Console.WriteLine($"      {line.TrimEnd()}");
        }
    }
}
else
{
    Console.WriteLine("Build failed — skipping all test suites.");
}

// Capacité 325 (Cross-platform Acceptance Harness) / 322 (Platform
// Support Matrix) : le même registre déclaratif tourne tel quel ici,
// qu'on soit dans l'environnement de développement Linux ou sur une vraie machine Windows —
// jamais transcrit à la main dans STATUS.md. Un seul adapter existe
// aujourd'hui (Windows, 309) ; macOS/Linux/Android/iOS (310-313)
// n'existent pas, donc n'apparaissent pas dans le rapport.
if (buildResult.ExitCode == 0)
{
    var matrix = PlatformSupportMatrixBuilder.Build();
    var matrixPath = Path.Combine(repoRoot, "platform-support-matrix.json");
    File.WriteAllText(matrixPath, JsonSerializer.Serialize(matrix, new JsonSerializerOptions { WriteIndented = true }));
    var supportedCount = matrix.Entries.Count(e => e.Supported);
    Console.WriteLine($"Platform support matrix ({matrix.Adapter} on {matrix.OperatingSystemDescription}): {supportedCount}/{matrix.Entries.Count} entries supported. Written to {matrixPath}");
}

var allPassed = buildResult.ExitCode == 0 && suites.Count > 0 && suites.All(s => s.Passed);

var report = new AcceptanceReport
{
    GeneratedAtUtc = DateTimeOffset.UtcNow,
    CorrelationId = correlationId,
    BuildSucceeded = buildResult.ExitCode == 0,
    BuildDuration = buildSw.Elapsed,
    AllPassed = allPassed,
    Suites = suites
};

var reportPath = Path.Combine(repoRoot, "acceptance-report.json");
File.WriteAllText(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));

Console.WriteLine();
Console.WriteLine($"=== Definition of Done: {(report.AllPassed ? "PASS" : "FAIL")} ===");
if (!report.AllPassed)
{
    foreach (var suite in report.Suites.Where(s => !s.Passed))
        Console.WriteLine($"  FAILING SUITE: {suite.Name} ({suite.TestsPassed}/{suite.TestsTotal} passed, exit={suite.ExitCode}, timedOut={suite.TimedOut})");
}
Console.WriteLine($"Report written to {reportPath}");

return report.AllPassed ? 0 : 1;

static string? FindRepoRoot(string startDir)
{
    var dir = new DirectoryInfo(startDir);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Auren.sln")))
        dir = dir.Parent;
    return dir?.FullName;
}

static async Task<(int ExitCode, string Stdout, bool TimedOut)> RunProcessAsync(string fileName, string arguments, string workingDir, TimeSpan timeout)
{
    var psi = new ProcessStartInfo
    {
        FileName = fileName,
        Arguments = arguments,
        WorkingDirectory = workingDir,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
    };

    using var process = Process.Start(psi) ?? throw new InvalidOperationException($"Failed to start {fileName} {arguments}");
    var stdoutTask = process.StandardOutput.ReadToEndAsync();
    var stderrTask = process.StandardError.ReadToEndAsync();

    using var cts = new CancellationTokenSource(timeout);
    try
    {
        await process.WaitForExitAsync(cts.Token);
    }
    catch (OperationCanceledException)
    {
        try { process.Kill(entireProcessTree: true); } catch { /* already gone */ }
        var partial = await stdoutTask;
        return (-1, partial, true);
    }

    var stdout = await stdoutTask;
    var stderr = await stderrTask;
    return (process.ExitCode, stdout + stderr, false);
}
