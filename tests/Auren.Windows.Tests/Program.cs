using System.Diagnostics;
using Auren.Contracts;
using Auren.Contracts.Sqlite;
using Auren.Windows;

// Same no-framework harness as every other *.Tests project in this repo.
//
// This sandbox is Linux, so the Win32-only paths (active window, focus,
// lock/sleep/restart/shutdown) can only be tested for graceful
// degradation (isWindowsOverride: false -> honest platform_not_supported,
// never an exception). Process listing/open/close genuinely run for real
// here too, since System.Diagnostics.Process is cross-platform in .NET —
// those are tested against real child processes, not mocked.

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
    var result = gateway.OpenApplication(ProcessRole.Tools, "/bin/sleep", "2", NewCorrelationId());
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

    var started = gateway.OpenApplication(ProcessRole.Tools, "/bin/sleep", "30", NewCorrelationId());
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

    // /bin/sleep is a headless process: CloseMainWindow() has nothing to
    // ask, so a graceful close genuinely cannot succeed — without
    // allowForce, the process must be left running, not killed anyway.
    var started = gateway.OpenApplication(ProcessRole.Tools, "/bin/sleep", "30", NewCorrelationId());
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
