using System.Diagnostics;
using Auren.Contracts;
using Auren.Contracts.Platform;
using Auren.Contracts.Sqlite;
using Auren.Windows;

// Same no-framework harness as every other *.Tests project in this repo.
//
// This Linux dev environment is Linux, so the Win32-only paths (active window, focus,
// lock/sleep/restart/shutdown) can only be tested for graceful
// degradation (isWindowsOverride: false -> honest platform_not_supported,
// never an exception). Process listing/open/close genuinely run for real
// here too, since System.Diagnostics.Process is cross-platform in .NET —
// those are tested against real child processes, not mocked.

// A real, headless, long-running child process to open/terminate/close
// against — no GUI, no NuGet package, present by default on both OSes.
(string Path, string Args) SleepCommand(int seconds) => OperatingSystem.IsWindows()
    ? (System.IO.Path.Combine(Environment.SystemDirectory, "PING.EXE"), $"-n {seconds + 1} 127.0.0.1")
    : ("/bin/sleep", seconds.ToString());

var results = new List<(string Name, bool Passed, string Detail)>();

{
    var (passed, detail) = TestGetActiveWindowDeniedWithoutGrant();
    results.Add(("get active window: denied without a grant, no exception", passed, detail));
}
{
    var (passed, detail) = TestGetActiveWindowHonestOnNonWindows();
    results.Add(("get active window: honest platform_not_supported on non-Windows", passed, detail));
}
{
    var (passed, detail) = TestFocusHonestOnNonWindows();
    results.Add(("focus application: honest platform_not_supported on non-Windows", passed, detail));
}
{
    var (passed, detail) = TestLockSleepRestartShutdownHonestOnNonWindows();
    results.Add(("lock/sleep/restart/shutdown: all honest platform_not_supported on non-Windows, none throws", passed, detail));
}
{
    var (passed, detail) = TestPowerActionsDeniedWithoutGrant();
    results.Add(("power actions: policy_denied without a grant, never reaches the platform check", passed, detail));
}
{
    var (passed, detail) = TestListProcessesRealAndFindsSelf();
    results.Add(("list processes: real enumeration finds this very test process", passed, detail));
}
{
    var (passed, detail) = TestOpenApplicationRealProcessStarts();
    results.Add(("open application: real child process starts and is independently observable by pid", passed, detail));
}
{
    var (passed, detail) = TestTerminateProcessRealForceKill();
    results.Add(("terminate process: a real long-running child is force-killed and confirmed gone", passed, detail));
}
{
    var (passed, detail) = TestCloseApplicationRefusesForceWhenNotAllowed();
    results.Add(("close application: a headless process with no main window is NOT force-killed when allowForce=false", passed, detail));
}
{
    var (passed, detail) = TestTerminateProcessDeniedWithoutGrant();
    results.Add(("terminate process: a grant covering list does not implicitly grant terminate", passed, detail));
}
{
    var (passed, detail) = TestTerminateUnknownProcessIdFailsCleanly();
    results.Add(("terminate process: an unknown pid fails cleanly as process_not_found, no exception", passed, detail));
}
{
    var (passed, detail) = TestListWindowsHonestOnNonWindows();
    results.Add(("list windows: honest platform_not_supported on non-Windows", passed, detail));
}
{
    var (passed, detail) = TestListMonitorsHonestOnNonWindows();
    results.Add(("list monitors: honest platform_not_supported on non-Windows", passed, detail));
}
{
    var (passed, detail) = TestMoveWindowHonestOnNonWindows();
    results.Add(("move window: honest platform_not_supported on non-Windows", passed, detail));
}
{
    var (passed, detail) = TestDisplayActionsDeniedWithoutGrant();
    results.Add(("display actions: policy_denied without a grant, never reaches the platform check", passed, detail));
}
{
    var (passed, detail) = TestVolumeActionsHonestOnNonWindows();
    results.Add(("volume get/set/mute: all honest platform_not_supported on non-Windows, none throws", passed, detail));
}
{
    var (passed, detail) = TestVolumeActionsDeniedWithoutGrant();
    results.Add(("volume actions: policy_denied without a grant, never reaches the platform check", passed, detail));
}
{
    var (passed, detail) = TestPerAppVolumeActionsHonestOnNonWindows();
    results.Add(("per-app volume list/set/mute: all honest platform_not_supported on non-Windows, none throws", passed, detail));
}
{
    var (passed, detail) = TestPerAppVolumeActionsDeniedWithoutGrant();
    results.Add(("per-app volume actions: policy_denied without a grant, never reaches the platform check", passed, detail));
}
{
    var (passed, detail) = TestPowerProfileActionsHonestOnNonWindows();
    results.Add(("power profile get/set: both honest platform_not_supported on non-Windows, none throws", passed, detail));
}
{
    var (passed, detail) = TestPowerProfileActionsDeniedWithoutGrant();
    results.Add(("power profile actions: policy_denied without a grant, never reaches the platform check", passed, detail));
}
{
    var (passed, detail) = TestRunElevatedHonestOnNonWindows();
    results.Add(("privilege broker: honest platform_not_supported on non-Windows", passed, detail));
}
{
    var (passed, detail) = TestRunElevatedDeniedWithoutGrant();
    results.Add(("privilege broker: policy_denied without a grant, never reaches the platform check", passed, detail));
}
{
    var (passed, detail) = TestWindowsHelloHonestOnNonWindows();
    results.Add(("windows hello: honest platform_not_supported on non-Windows", passed, detail));
}
{
    var (passed, detail) = TestWindowsHelloDeniedWithoutGrant();
    results.Add(("windows hello: policy_denied without a grant, never reaches the platform check", passed, detail));
}
{
    var (passed, detail) = TestDesktopStateHonestOnNonWindows();
    results.Add(("desktop state: honest platform_not_supported on non-Windows", passed, detail));
}
{
    var (passed, detail) = TestDesktopStateDeniedWithoutGrant();
    results.Add(("desktop state: policy_denied without a grant, never reaches the platform check", passed, detail));
}
{
    var (passed, detail) = TestListSessionsHonestOnNonWindows();
    results.Add(("multi-session: honest platform_not_supported on non-Windows", passed, detail));
}
{
    var (passed, detail) = TestListSessionsDeniedWithoutGrant();
    results.Add(("multi-session: policy_denied without a grant, never reaches the platform check", passed, detail));
}
{
    var (passed, detail) = TestCaptureFullScreenHonestOnNonWindows();
    results.Add(("screen capture (full): honest platform_not_supported on non-Windows", passed, detail));
}
{
    var (passed, detail) = TestCaptureActiveWindowHonestOnNonWindows();
    results.Add(("screen capture (active window): honest platform_not_supported on non-Windows", passed, detail));
}
{
    var (passed, detail) = TestScreenActionsDeniedWithoutGrant();
    results.Add(("screen capture: policy_denied without a grant, never reaches the platform check", passed, detail));
}
{
    var (passed, detail) = TestOcrHonestOnNonWindows();
    results.Add(("OCR: honest platform_not_supported on non-Windows", passed, detail));
}
{
    var (passed, detail) = TestOcrDeniedWithoutGrant();
    results.Add(("OCR: policy_denied without a grant, never reaches the platform check", passed, detail));
}
{
    var (passed, detail) = TestAccessibilityTreeHonestOnNonWindows();
    results.Add(("accessibility tree: honest platform_not_supported on non-Windows", passed, detail));
}
{
    var (passed, detail) = TestAccessibilityTreeDeniedWithoutGrant();
    results.Add(("accessibility tree: policy_denied without a grant, never reaches the platform check", passed, detail));
}
{
    var (passed, detail) = TestPrivacyGuardDetectsPasswordManagerTitles();
    results.Add(("privacy guard: default denylist flags common password manager titles, not ordinary ones", passed, detail));
}
{
    var (passed, detail) = TestPrivacyGuardRedactsOverlappingPrivateWindow();
    results.Add(("privacy guard: blacks out exactly the overlapping region of a private window, nothing else", passed, detail));
}
{
    var (passed, detail) = TestPrivacyGuardIgnoresNonOverlappingPrivateWindow();
    results.Add(("privacy guard: a private window entirely outside the captured region redacts nothing", passed, detail));
}
{
    var (passed, detail) = TestBmpEncodeRoundTripsHeaderFields();
    results.Add(("BMP encoder: header fields match width/height/pixel data length", passed, detail));
}
{
    var (passed, detail) = TestPlatformSupportMatrixCoversAll14Capabilities();
    results.Add(("platform support matrix (325/322): registry covers all 14 capability numbers 83-96", passed, detail));
}
{
    var (passed, detail) = TestPlatformSupportMatrixIsDeterministic();
    results.Add(("platform support matrix: same OS override twice -> identical entries (reproducible, versioned)", passed, detail));
}
{
    var (passed, detail) = TestPlatformSupportMatrixOnWindowsAllSupported();
    results.Add(("platform support matrix: isWindowsOverride=true -> every entry reports Supported", passed, detail));
}
{
    var (passed, detail) = TestPlatformSupportMatrixOnNonWindowsMatchesGatewayBehavior();
    results.Add(("platform support matrix: isWindowsOverride=false -> matches WindowsNativeGateway's actual platform_not_supported split", passed, detail));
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
    var dir = Path.Combine(Path.GetTempPath(), "auren-windows-tests-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    return dir;
}

static (WindowsNativeGateway Gateway, PolicyEngine Policy, AuditLog AuditLog) NewStack(
    IEnumerable<(ProcessRole Subject, string ResourcePattern, string[] Actions, RiskLevel MaxRisk)> grants,
    bool? isWindowsOverride = false)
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
    var gateway = new WindowsNativeGateway(policy, auditLog, isWindowsOverride);
    return (gateway, policy, auditLog);
}

static string NewCorrelationId() => Guid.NewGuid().ToString("N");

(bool, string) TestGetActiveWindowDeniedWithoutGrant()
{
    var (gateway, _, _) = NewStack([]);
    var result = gateway.GetActiveWindow(ProcessRole.Tools, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("policy_denied") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestGetActiveWindowHonestOnNonWindows()
{
    var (gateway, _, _) = NewStack([(ProcessRole.Tools, "windows:window", new[] { "get_active" }, RiskLevel.Low)], isWindowsOverride: false);
    var result = gateway.GetActiveWindow(ProcessRole.Tools, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("platform_not_supported") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestFocusHonestOnNonWindows()
{
    var (gateway, _, _) = NewStack([(ProcessRole.Tools, "windows:window", new[] { "focus" }, RiskLevel.Low)], isWindowsOverride: false);
    var result = gateway.FocusApplication(ProcessRole.Tools, Environment.ProcessId, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("platform_not_supported") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestLockSleepRestartShutdownHonestOnNonWindows()
{
    var (gateway, _, _) = NewStack(
    [
        (ProcessRole.Tools, "windows:power", new[] { "lock", "sleep", "restart", "shutdown" }, RiskLevel.High)
    ], isWindowsOverride: false);

    var lockResult = gateway.Lock(ProcessRole.Tools, NewCorrelationId());
    var sleepResult = gateway.Sleep(ProcessRole.Tools, NewCorrelationId());
    var restartResult = gateway.Restart(ProcessRole.Tools, force: false, NewCorrelationId());
    var shutdownResult = gateway.Shutdown(ProcessRole.Tools, force: false, NewCorrelationId());

    var ok = !lockResult.Success && !sleepResult.Success && !restartResult.Success && !shutdownResult.Success
        && (lockResult.Error?.StartsWith("platform_not_supported") ?? false)
        && (sleepResult.Error?.StartsWith("platform_not_supported") ?? false)
        && (restartResult.Error?.StartsWith("platform_not_supported") ?? false)
        && (shutdownResult.Error?.StartsWith("platform_not_supported") ?? false);

    return (ok, ok ? "" : $"lock={lockResult.Error} sleep={sleepResult.Error} restart={restartResult.Error} shutdown={shutdownResult.Error}");
}

(bool, string) TestPowerActionsDeniedWithoutGrant()
{
    var (gateway, _, _) = NewStack([], isWindowsOverride: false);
    var result = gateway.Shutdown(ProcessRole.Tools, force: false, NewCorrelationId());
    // Must be policy_denied, not platform_not_supported — authorization
    // happens before the platform check, so a caller without a grant
    // never learns anything about the host OS.
    var ok = !result.Success && (result.Error?.StartsWith("policy_denied") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestListProcessesRealAndFindsSelf()
{
    var (gateway, _, _) = NewStack([(ProcessRole.Tools, "windows:process", new[] { "list" }, RiskLevel.Low)]);
    var result = gateway.ListProcesses(ProcessRole.Tools, NewCorrelationId());
    var foundSelf = result.Processes?.Any(p => p.ProcessId == Environment.ProcessId) ?? false;
    var ok = result.Success && (result.Processes?.Count ?? 0) > 0 && foundSelf;
    return (ok, ok ? "" : $"Success={result.Success} count={result.Processes?.Count} foundSelf={foundSelf}");
}

(bool, string) TestOpenApplicationRealProcessStarts()
{
    var (gateway, _, _) = NewStack([(ProcessRole.Tools, "windows:window", new[] { "open" }, RiskLevel.Medium)]);
    var (sleepPath, sleepArgs) = SleepCommand(2);
    var result = gateway.OpenApplication(ProcessRole.Tools, sleepPath, sleepArgs, NewCorrelationId());
    if (!result.Success || result.ProcessId is null)
        return (false, $"Success={result.Success} Error={result.Error}");

    bool reallyRunning;
    try { reallyRunning = !Process.GetProcessById(result.ProcessId.Value).HasExited; }
    catch (ArgumentException) { reallyRunning = false; }
    finally
    {
        // Clean up regardless of outcome.
        try { Process.GetProcessById(result.ProcessId.Value).Kill(); } catch { }
    }

    return (reallyRunning, reallyRunning ? "" : $"pid={result.ProcessId} was not actually running right after OpenApplication reported success");
}

(bool, string) TestTerminateProcessRealForceKill()
{
    var (gateway, _, _) = NewStack(
    [
        (ProcessRole.Tools, "windows:window", new[] { "open" }, RiskLevel.Medium),
        (ProcessRole.Tools, "windows:process", new[] { "terminate" }, RiskLevel.High)
    ]);

    var (sleepPath, sleepArgs) = SleepCommand(30);
    var started = gateway.OpenApplication(ProcessRole.Tools, sleepPath, sleepArgs, NewCorrelationId());
    if (!started.Success || started.ProcessId is null)
        return (false, $"setup failed: Success={started.Success} Error={started.Error}");

    var result = gateway.TerminateProcess(ProcessRole.Tools, started.ProcessId.Value, allowForce: true, NewCorrelationId());

    bool reallyGone;
    try { reallyGone = Process.GetProcessById(started.ProcessId.Value).HasExited; }
    catch (ArgumentException) { reallyGone = true; }

    var ok = result.Success && result.Forced && reallyGone;
    return (ok, ok ? "" : $"Success={result.Success} Forced={result.Forced} reallyGone={reallyGone} Error={result.Error}");
}

(bool, string) TestCloseApplicationRefusesForceWhenNotAllowed()
{
    var (gateway, _, _) = NewStack(
    [
        (ProcessRole.Tools, "windows:window", new[] { "open", "close" }, RiskLevel.Medium)
    ]);

    // A headless console process: CloseMainWindow() has nothing reliable to
    // ask, so a graceful close genuinely cannot succeed — without
    // allowForce, the process must be left running, not killed anyway.
    var (sleepPath, sleepArgs) = SleepCommand(30);
    var started = gateway.OpenApplication(ProcessRole.Tools, sleepPath, sleepArgs, NewCorrelationId());
    if (!started.Success || started.ProcessId is null)
        return (false, $"setup failed: Success={started.Success} Error={started.Error}");

    try
    {
        var result = gateway.CloseApplication(ProcessRole.Tools, started.ProcessId.Value, allowForce: false, NewCorrelationId());

        bool stillRunning;
        try { stillRunning = !Process.GetProcessById(started.ProcessId.Value).HasExited; }
        catch (ArgumentException) { stillRunning = false; }

        var ok = !result.Success && stillRunning;
        return (ok, ok ? "" : $"Success={result.Success} Error={result.Error} stillRunning={stillRunning}");
    }
    finally
    {
        try { Process.GetProcessById(started.ProcessId.Value).Kill(); } catch { }
    }
}

(bool, string) TestTerminateProcessDeniedWithoutGrant()
{
    var (gateway, _, _) = NewStack(
    [
        (ProcessRole.Tools, "windows:process", new[] { "list" }, RiskLevel.Low)
    ]);

    var result = gateway.TerminateProcess(ProcessRole.Tools, Environment.ProcessId, allowForce: true, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("policy_denied") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestTerminateUnknownProcessIdFailsCleanly()
{
    var (gateway, _, _) = NewStack([(ProcessRole.Tools, "windows:process", new[] { "terminate" }, RiskLevel.High)]);
    const int implausiblePid = 2_000_000_000;
    var result = gateway.TerminateProcess(ProcessRole.Tools, implausiblePid, allowForce: true, NewCorrelationId());
    var ok = !result.Success && result.Error == "process_not_found";
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestListWindowsHonestOnNonWindows()
{
    var (gateway, _, _) = NewStack([(ProcessRole.Tools, "windows:display", new[] { "list_windows" }, RiskLevel.Low)], isWindowsOverride: false);
    var result = gateway.ListWindows(ProcessRole.Tools, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("platform_not_supported") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestListMonitorsHonestOnNonWindows()
{
    var (gateway, _, _) = NewStack([(ProcessRole.Tools, "windows:display", new[] { "list_monitors" }, RiskLevel.Low)], isWindowsOverride: false);
    var result = gateway.ListMonitors(ProcessRole.Tools, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("platform_not_supported") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestMoveWindowHonestOnNonWindows()
{
    var (gateway, _, _) = NewStack([(ProcessRole.Tools, "windows:display", new[] { "move_window" }, RiskLevel.Medium)], isWindowsOverride: false);
    var result = gateway.MoveApplicationWindow(ProcessRole.Tools, Environment.ProcessId, 0, 0, 800, 600, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("platform_not_supported") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestDisplayActionsDeniedWithoutGrant()
{
    var (gateway, _, _) = NewStack([], isWindowsOverride: false);
    var result = gateway.ListWindows(ProcessRole.Tools, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("policy_denied") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestVolumeActionsHonestOnNonWindows()
{
    var (gateway, _, _) = NewStack(
    [
        (ProcessRole.Tools, "windows:volume", new[] { "get", "set", "mute" }, RiskLevel.Medium)
    ], isWindowsOverride: false);

    var getResult = gateway.GetMasterVolume(ProcessRole.Tools, NewCorrelationId());
    var setResult = gateway.SetMasterVolume(ProcessRole.Tools, 0.5f, NewCorrelationId());
    var muteResult = gateway.SetMasterMute(ProcessRole.Tools, true, NewCorrelationId());

    var ok = !getResult.Success && !setResult.Success && !muteResult.Success
        && (getResult.Error?.StartsWith("platform_not_supported") ?? false)
        && (setResult.Error?.StartsWith("platform_not_supported") ?? false)
        && (muteResult.Error?.StartsWith("platform_not_supported") ?? false);

    return (ok, ok ? "" : $"get={getResult.Error} set={setResult.Error} mute={muteResult.Error}");
}

(bool, string) TestVolumeActionsDeniedWithoutGrant()
{
    var (gateway, _, _) = NewStack([], isWindowsOverride: false);
    var result = gateway.GetMasterVolume(ProcessRole.Tools, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("policy_denied") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestPerAppVolumeActionsHonestOnNonWindows()
{
    var (gateway, _, _) = NewStack(
    [
        (ProcessRole.Tools, "windows:volume", new[] { "list_sessions", "set_session", "mute_session" }, RiskLevel.Medium)
    ], isWindowsOverride: false);

    var listResult = gateway.ListAudioSessions(ProcessRole.Tools, NewCorrelationId());
    var setResult = gateway.SetSessionVolume(ProcessRole.Tools, Environment.ProcessId, 0.5f, NewCorrelationId());
    var muteResult = gateway.SetSessionMute(ProcessRole.Tools, Environment.ProcessId, true, NewCorrelationId());

    var ok = !listResult.Success && !setResult.Success && !muteResult.Success
        && (listResult.Error?.StartsWith("platform_not_supported") ?? false)
        && (setResult.Error?.StartsWith("platform_not_supported") ?? false)
        && (muteResult.Error?.StartsWith("platform_not_supported") ?? false);

    return (ok, ok ? "" : $"list={listResult.Error} set={setResult.Error} mute={muteResult.Error}");
}

(bool, string) TestPerAppVolumeActionsDeniedWithoutGrant()
{
    var (gateway, _, _) = NewStack([], isWindowsOverride: false);
    var result = gateway.ListAudioSessions(ProcessRole.Tools, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("policy_denied") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestPowerProfileActionsHonestOnNonWindows()
{
    var (gateway, _, _) = NewStack(
    [
        (ProcessRole.Tools, "windows:power", new[] { "get_profile", "set_profile" }, RiskLevel.Medium)
    ], isWindowsOverride: false);

    var getResult = gateway.GetPowerProfile(ProcessRole.Tools, NewCorrelationId());
    var setResult = gateway.SetPowerProfile(ProcessRole.Tools, PowerProfile.Work, NewCorrelationId());

    var ok = !getResult.Success && !setResult.Success
        && (getResult.Error?.StartsWith("platform_not_supported") ?? false)
        && (setResult.Error?.StartsWith("platform_not_supported") ?? false);

    return (ok, ok ? "" : $"get={getResult.Error} set={setResult.Error}");
}

(bool, string) TestPowerProfileActionsDeniedWithoutGrant()
{
    var (gateway, _, _) = NewStack([], isWindowsOverride: false);
    var result = gateway.GetPowerProfile(ProcessRole.Tools, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("policy_denied") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestRunElevatedHonestOnNonWindows()
{
    var (gateway, _, _) = NewStack([(ProcessRole.Tools, "windows:privilege_broker", new[] { "elevate" }, RiskLevel.High)], isWindowsOverride: false);
    var result = gateway.RunElevated(ProcessRole.Tools, "/bin/true", "", NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("platform_not_supported") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestRunElevatedDeniedWithoutGrant()
{
    var (gateway, _, _) = NewStack([], isWindowsOverride: false);
    var result = gateway.RunElevated(ProcessRole.Tools, "/bin/true", "", NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("policy_denied") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestWindowsHelloHonestOnNonWindows()
{
    var (gateway, _, _) = NewStack([(ProcessRole.Tools, "windows:hello", new[] { "verify" }, RiskLevel.High)], isWindowsOverride: false);
    var result = gateway.RequestSensitiveActionVerification(ProcessRole.Tools, "test", NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("platform_not_supported") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestWindowsHelloDeniedWithoutGrant()
{
    var (gateway, _, _) = NewStack([], isWindowsOverride: false);
    var result = gateway.RequestSensitiveActionVerification(ProcessRole.Tools, "test", NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("policy_denied") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestDesktopStateHonestOnNonWindows()
{
    var (gateway, _, _) = NewStack([(ProcessRole.Tools, "windows:desktop", new[] { "get_state" }, RiskLevel.Low)], isWindowsOverride: false);
    var result = gateway.GetDesktopState(ProcessRole.Tools, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("platform_not_supported") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestDesktopStateDeniedWithoutGrant()
{
    var (gateway, _, _) = NewStack([], isWindowsOverride: false);
    var result = gateway.GetDesktopState(ProcessRole.Tools, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("policy_denied") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestListSessionsHonestOnNonWindows()
{
    var (gateway, _, _) = NewStack([(ProcessRole.Tools, "windows:session", new[] { "list" }, RiskLevel.Low)], isWindowsOverride: false);
    var result = gateway.ListSessions(ProcessRole.Tools, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("platform_not_supported") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestListSessionsDeniedWithoutGrant()
{
    var (gateway, _, _) = NewStack([], isWindowsOverride: false);
    var result = gateway.ListSessions(ProcessRole.Tools, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("policy_denied") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestCaptureFullScreenHonestOnNonWindows()
{
    var (gateway, _, _) = NewStack([(ProcessRole.Tools, "windows:screen", new[] { "capture_full" }, RiskLevel.High)], isWindowsOverride: false);
    var result = gateway.CaptureFullScreen(ProcessRole.Tools, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("platform_not_supported") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestCaptureActiveWindowHonestOnNonWindows()
{
    var (gateway, _, _) = NewStack([(ProcessRole.Tools, "windows:screen", new[] { "capture_active_window" }, RiskLevel.High)], isWindowsOverride: false);
    var result = gateway.CaptureActiveWindow(ProcessRole.Tools, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("platform_not_supported") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestScreenActionsDeniedWithoutGrant()
{
    var (gateway, _, _) = NewStack([], isWindowsOverride: false);
    var result = gateway.CaptureFullScreen(ProcessRole.Tools, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("policy_denied") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestOcrHonestOnNonWindows()
{
    var (gateway, _, _) = NewStack([(ProcessRole.Tools, "windows:vision", new[] { "ocr" }, RiskLevel.High)], isWindowsOverride: false);
    var result = gateway.RecognizeText(ProcessRole.Tools, "/tmp/whatever.bmp", NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("platform_not_supported") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestOcrDeniedWithoutGrant()
{
    var (gateway, _, _) = NewStack([], isWindowsOverride: false);
    var result = gateway.RecognizeText(ProcessRole.Tools, "/tmp/whatever.bmp", NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("policy_denied") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestAccessibilityTreeHonestOnNonWindows()
{
    var (gateway, _, _) = NewStack([(ProcessRole.Tools, "windows:accessibility", new[] { "get_tree" }, RiskLevel.High)], isWindowsOverride: false);
    var result = gateway.GetAccessibilityTree(ProcessRole.Tools, Environment.ProcessId, 3, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("platform_not_supported") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestAccessibilityTreeDeniedWithoutGrant()
{
    var (gateway, _, _) = NewStack([], isWindowsOverride: false);
    var result = gateway.GetAccessibilityTree(ProcessRole.Tools, Environment.ProcessId, 3, NewCorrelationId());
    var ok = !result.Success && (result.Error?.StartsWith("policy_denied") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

(bool, string) TestPrivacyGuardDetectsPasswordManagerTitles()
{
    var flagsKeePass = ScreenPrivacyGuard.IsPrivate("KeePass - vault.kdbx");
    var flagsPassword = ScreenPrivacyGuard.IsPrivate("Enter your Password");
    var ignoresOrdinary = !ScreenPrivacyGuard.IsPrivate("Windows PowerShell");
    var ignoresNull = !ScreenPrivacyGuard.IsPrivate(null);

    var ok = flagsKeePass && flagsPassword && ignoresOrdinary && ignoresNull;
    return (ok, ok ? "" : $"KeePass={flagsKeePass} Password={flagsPassword} ordinary_ignored={ignoresOrdinary} null_ignored={ignoresNull}");
}

(bool, string) TestPrivacyGuardRedactsOverlappingPrivateWindow()
{
    // 4x4 buffer, all pixels set to a known non-black sentinel value.
    const int width = 4, height = 4;
    var pixels = new byte[width * height * 4];
    for (var i = 0; i < pixels.Length; i += 4) { pixels[i] = 10; pixels[i + 1] = 20; pixels[i + 2] = 30; pixels[i + 3] = 255; }

    // Private window covers the top-left 2x2 quadrant of the capture.
    var windows = new List<(string, int, int, int, int)> { ("1Password", 0, 0, 2, 2) };
    var redactedCount = ScreenPrivacyGuard.RedactPrivateWindows(pixels, width, height, captureLeft: 0, captureTop: 0, windows);

    var topLeftBlack = pixels[0] == 0 && pixels[1] == 0 && pixels[2] == 0 && pixels[3] == 255;
    var outsideUntouched = pixels[(2 * 4)] == 10 && pixels[(2 * 4) + 1] == 20 && pixels[(2 * 4) + 2] == 30; // pixel (2,0), outside the redacted quadrant

    var ok = redactedCount == 1 && topLeftBlack && outsideUntouched;
    return (ok, ok ? "" : $"redactedCount={redactedCount} topLeftBlack={topLeftBlack} outsideUntouched={outsideUntouched}");
}

(bool, string) TestPrivacyGuardIgnoresNonOverlappingPrivateWindow()
{
    const int width = 4, height = 4;
    var pixels = new byte[width * height * 4];
    for (var i = 0; i < pixels.Length; i += 4) { pixels[i] = 10; pixels[i + 1] = 20; pixels[i + 2] = 30; pixels[i + 3] = 255; }
    var original = (byte[])pixels.Clone();

    // Private window is entirely outside the captured region (far to the right).
    var windows = new List<(string, int, int, int, int)> { ("Bitwarden", 1000, 1000, 50, 50) };
    var redactedCount = ScreenPrivacyGuard.RedactPrivateWindows(pixels, width, height, captureLeft: 0, captureTop: 0, windows);

    var unchanged = pixels.SequenceEqual(original);
    var ok = redactedCount == 0 && unchanged;
    return (ok, ok ? "" : $"redactedCount={redactedCount} unchanged={unchanged}");
}

(bool, string) TestBmpEncodeRoundTripsHeaderFields()
{
    const int width = 3, height = 2;
    var pixels = new byte[width * height * 4];
    for (var i = 0; i < pixels.Length; i++) pixels[i] = (byte)i;

    var bmp = BmpEncoder.Encode(width, height, pixels);

    var magicOk = bmp[0] == (byte)'B' && bmp[1] == (byte)'M';
    var fileSize = BitConverter.ToInt32(bmp, 2);
    var pixelDataOffset = BitConverter.ToInt32(bmp, 10);
    var headerWidth = BitConverter.ToInt32(bmp, 18);
    var headerHeight = BitConverter.ToInt32(bmp, 22);
    var bitCount = BitConverter.ToInt16(bmp, 28);
    var tail = bmp[pixelDataOffset..];

    var ok = magicOk
        && fileSize == bmp.Length
        && pixelDataOffset == 54
        && headerWidth == width
        && headerHeight == -height // top-down DIB
        && bitCount == 32
        && tail.SequenceEqual(pixels);

    return (ok, ok ? "" : $"magicOk={magicOk} fileSize={fileSize}/{bmp.Length} offset={pixelDataOffset} w={headerWidth} h={headerHeight} bits={bitCount} tailMatches={tail.SequenceEqual(pixels)}");
}

(bool, string) TestPlatformSupportMatrixCoversAll14Capabilities()
{
    var report = PlatformSupportMatrixBuilder.Build(isWindowsOverride: true);
    var distinctNumbers = report.Entries.Select(e => e.CapabilityNumber).Distinct().OrderBy(n => n).ToArray();
    var expected = Enumerable.Range(83, 14).ToArray(); // 83..96 inclusive

    var ok = distinctNumbers.SequenceEqual(expected) && report.SchemaVersion == PlatformSupportMatrixReport.CurrentSchemaVersion;
    return (ok, ok ? "" : $"numbers=[{string.Join(",", distinctNumbers)}] schemaVersion={report.SchemaVersion}");
}

(bool, string) TestPlatformSupportMatrixIsDeterministic()
{
    var first = PlatformSupportMatrixBuilder.Build(isWindowsOverride: false);
    var second = PlatformSupportMatrixBuilder.Build(isWindowsOverride: false);

    // Record equality on PlatformSupportMatrixReport would compare the
    // IReadOnlyList<T> by reference, not structurally, so each entry is
    // compared field by field instead — same as ContextBudgetBuilder's
    // own reproducibility test elsewhere in this repo.
    var ok = first.Entries.Count == second.Entries.Count
        && first.Entries.Zip(second.Entries, (a, b) =>
            a.CapabilityNumber == b.CapabilityNumber && a.Name == b.Name && a.Resource == b.Resource
            && a.Supported == b.Supported && a.Reason == b.Reason).All(x => x);

    return (ok, ok ? "" : $"firstCount={first.Entries.Count} secondCount={second.Entries.Count}");
}

(bool, string) TestPlatformSupportMatrixOnWindowsAllSupported()
{
    var report = PlatformSupportMatrixBuilder.Build(isWindowsOverride: true);
    var allSupported = report.Entries.All(e => e.Supported);
    var noneMentionsNotSupported = report.Entries.All(e => !e.Reason.Contains("platform_not_supported"));

    var ok = allSupported && noneMentionsNotSupported;
    return (ok, ok ? "" : $"allSupported={allSupported} noneMentionsNotSupported={noneMentionsNotSupported}");
}

(bool, string) TestPlatformSupportMatrixOnNonWindowsMatchesGatewayBehavior()
{
    var report = PlatformSupportMatrixBuilder.Build(isWindowsOverride: false);

    // The three entries that are genuinely cross-platform in
    // WindowsNativeGateway today (verified by reading it, not guessed):
    // 87 open/close (System.Diagnostics.Process.Start/CloseMainWindow),
    // 92 process list/terminate (System.Diagnostics.Process), and 85
    // redaction (pure pixel-buffer math, ScreenPrivacyGuard).
    var crossPlatformSupported = report.Entries
        .Where(e => e.Resource is "windows:window (open, close)" or "windows:process" or "windows:screen (guard intégré)")
        .All(e => e.Supported);

    var everythingElseDegraded = report.Entries
        .Where(e => e.Resource is not ("windows:window (open, close)" or "windows:process" or "windows:screen (guard intégré)"))
        .All(e => !e.Supported && e.Reason.StartsWith("platform_not_supported"));

    var expectedSupportedCount = 3;
    var actualSupportedCount = report.Entries.Count(e => e.Supported);

    var ok = crossPlatformSupported && everythingElseDegraded && actualSupportedCount == expectedSupportedCount;
    return (ok, ok ? "" : $"crossPlatformSupported={crossPlatformSupported} everythingElseDegraded={everythingElseDegraded} supportedCount={actualSupportedCount}/{expectedSupportedCount}");
}
