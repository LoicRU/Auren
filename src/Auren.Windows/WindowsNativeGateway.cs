using System.Diagnostics;
using System.Runtime.Versioning;
using Auren.Contracts;

namespace Auren.Windows;

/// <summary>
/// Capacités 086, 087, 091 et 092 du manuel (contrôle natif Windows —
/// fenêtre active, ouverture/fermeture/focus d'applications, alimentation
/// système, inspection/arrêt de processus). Point d'entrée unique, même
/// structure que FileGateway/EmailCalendarGateway : autorisation Policy
/// Engine par action avant tout appel réel, puis reçu d'audit — jamais
/// l'inverse.
///
/// Restent à faire (voir STATUS.md) : 088 (gestion fenêtres/multi-écrans),
/// 089 (contrôle volume, nécessite l'API Core Audio COM), 090 (profils
/// d'alimentation Gaming/Work/Idle), 093-096 (Privilege Broker, Windows
/// Hello, comportement Secure Desktop, multi-session) et 083-085 (vision
/// écran, OCR, redaction avant cloud).
///
/// Sur un système non-Windows (ce bac à sable), les méthodes qui dépendent
/// de Win32 pur (fenêtre active, focus, alimentation) retournent un échec
/// honnête platform_not_supported plutôt que de planter ou de prétendre
/// avoir réussi. Lister/fermer/terminer un processus repose sur
/// System.Diagnostics.Process — réellement cross-platform dans .NET — et
/// fonctionne donc pour de vrai ici aussi, pas seulement sur Windows.
/// </summary>
public sealed class WindowsNativeGateway
{
    private readonly PolicyEngine _policy;
    private readonly AuditLog _auditLog;
    private readonly bool _isWindows;

    private const string WindowResource = "windows:window";
    private const string PowerResource = "windows:power";
    private const string ProcessResource = "windows:process";

    /// <param name="isWindowsOverride">
    /// Test-only. Leave null in production — it defaults to the real
    /// OperatingSystem.IsWindows(). Forcing it to true on a non-Windows
    /// machine does NOT simulate Windows: the underlying P/Invoke calls
    /// will genuinely try to resolve user32.dll/powrprof.dll/advapi32.dll
    /// and throw DllNotFoundException, uncaught. Only ever pass true here
    /// when actually running on Windows (e.g. to bypass a CI runner's own
    /// OS detection); tests on this Linux sandbox must only exercise
    /// false or the default.
    /// </param>
    public WindowsNativeGateway(PolicyEngine policy, AuditLog auditLog, bool? isWindowsOverride = null)
    {
        _policy = policy;
        _auditLog = auditLog;
        _isWindows = isWindowsOverride ?? OperatingSystem.IsWindows();
    }

    /// <summary>
    /// Same runtime value as the <c>_isWindows</c> field, but tagged so the
    /// platform-compatibility analyzer treats every call guarded by it as
    /// Windows-supported — the field alone compiles fine (P/Invoke
    /// declarations resolve lazily) but triggers CA1416 without this,
    /// since the analyzer can't see through a plain bool field the way it
    /// understands OperatingSystem.IsWindows() itself.
    /// </summary>
    [SupportedOSPlatformGuard("windows")]
    private bool IsWindowsPlatform => _isWindows;

    // ---- 086: fenêtre active ----

    public ActiveWindowResult GetActiveWindow(ProcessRole caller, string correlationId)
    {
        var decision = Authorize(caller, WindowResource, "get_active", RiskLevel.Low, correlationId);
        if (!decision.Allowed)
            return new ActiveWindowResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, WindowResource, "get_active", false, "platform_not_supported", correlationId);
            return new ActiveWindowResult { Success = false, Error = "platform_not_supported: active window detection needs Win32 (GetForegroundWindow)" };
        }

        var (title, processId) = WindowInterop.GetActive();
        if (processId == 0)
        {
            Receipt(caller, WindowResource, "get_active", false, "no_foreground_window", correlationId);
            return new ActiveWindowResult { Success = false, Error = "no_foreground_window" };
        }

        string? processName = null;
        try { processName = Process.GetProcessById(processId).ProcessName; }
        catch { /* exited between the two calls — title/pid are still a valid snapshot */ }

        Receipt(caller, WindowResource, "get_active", true, $"pid={processId} process={processName}", correlationId);
        return new ActiveWindowResult { Success = true, Title = title, ProcessId = processId, ProcessName = processName };
    }

    // ---- 087: ouverture / focus / fermeture ----

    public AppActionResult OpenApplication(ProcessRole caller, string path, string? arguments, string correlationId)
    {
        var decision = Authorize(caller, WindowResource, "open", RiskLevel.Medium, correlationId);
        if (!decision.Allowed)
            return new AppActionResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        try
        {
            var psi = new ProcessStartInfo(path) { UseShellExecute = true };
            if (!string.IsNullOrEmpty(arguments)) psi.Arguments = arguments;
            using var started = Process.Start(psi);
            if (started is null)
            {
                Receipt(caller, WindowResource, "open", false, "process_did_not_start", correlationId);
                return new AppActionResult { Success = false, Error = "process_did_not_start" };
            }

            Receipt(caller, WindowResource, "open", true, $"pid={started.Id}", correlationId);
            return new AppActionResult { Success = true, ProcessId = started.Id };
        }
        catch (Exception ex)
        {
            Receipt(caller, WindowResource, "open", false, ex.Message, correlationId);
            return new AppActionResult { Success = false, Error = $"open_failed: {ex.Message}" };
        }
    }

    public AppActionResult FocusApplication(ProcessRole caller, int processId, string correlationId)
    {
        var decision = Authorize(caller, WindowResource, "focus", RiskLevel.Low, correlationId);
        if (!decision.Allowed)
            return new AppActionResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, WindowResource, "focus", false, "platform_not_supported", correlationId);
            return new AppActionResult { Success = false, Error = "platform_not_supported: window focus needs Win32 (SetForegroundWindow)" };
        }

        try
        {
            using var proc = Process.GetProcessById(processId);
            var handle = proc.MainWindowHandle;
            if (handle == IntPtr.Zero)
            {
                Receipt(caller, WindowResource, "focus", false, "no_main_window", correlationId);
                return new AppActionResult { Success = false, ProcessId = processId, Error = "no_main_window" };
            }

            var focused = WindowInterop.FocusMainWindow(handle);
            Receipt(caller, WindowResource, "focus", focused, focused ? null : "focus_not_confirmed", correlationId);
            return new AppActionResult { Success = focused, ProcessId = processId, Error = focused ? null : "focus_not_confirmed" };
        }
        catch (ArgumentException)
        {
            Receipt(caller, WindowResource, "focus", false, "process_not_found", correlationId);
            return new AppActionResult { Success = false, ProcessId = processId, Error = "process_not_found" };
        }
    }

    public AppActionResult CloseApplication(ProcessRole caller, int processId, bool allowForce, string correlationId)
    {
        var decision = Authorize(caller, WindowResource, "close", RiskLevel.Medium, correlationId);
        if (!decision.Allowed)
            return new AppActionResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        var (success, forced, error) = ProcessControl.TryClose(processId, allowForce, TimeSpan.FromSeconds(3));
        Receipt(caller, WindowResource, "close", success, success ? (forced ? "forced" : "graceful") : error, correlationId);
        return new AppActionResult { Success = success, ProcessId = processId, Error = error };
    }

    // ---- 091: alimentation système ----

    public SystemPowerActionResult Lock(ProcessRole caller, string correlationId) =>
        RunPowerAction(caller, "lock", RiskLevel.Low, correlationId, () => IsWindowsPlatform ? SystemPowerInterop.Lock() : ((bool, int?)?)null);

    public SystemPowerActionResult Sleep(ProcessRole caller, string correlationId) =>
        RunPowerAction(caller, "sleep", RiskLevel.Medium, correlationId, () => IsWindowsPlatform ? SystemPowerInterop.Sleep() : ((bool, int?)?)null);

    public SystemPowerActionResult Restart(ProcessRole caller, bool force, string correlationId) =>
        RunPowerAction(caller, "restart", RiskLevel.High, correlationId, () => IsWindowsPlatform ? SystemPowerInterop.Restart(force) : ((bool, int?)?)null);

    public SystemPowerActionResult Shutdown(ProcessRole caller, bool force, string correlationId) =>
        RunPowerAction(caller, "shutdown", RiskLevel.High, correlationId, () => IsWindowsPlatform ? SystemPowerInterop.Shutdown(force) : ((bool, int?)?)null);

    private SystemPowerActionResult RunPowerAction(ProcessRole caller, string action, RiskLevel risk, string correlationId, Func<(bool, int?)?> run)
    {
        var decision = Authorize(caller, PowerResource, action, risk, correlationId);
        if (!decision.Allowed)
            return new SystemPowerActionResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        var result = run();
        if (result is null)
        {
            Receipt(caller, PowerResource, action, false, "platform_not_supported", correlationId);
            return new SystemPowerActionResult { Success = false, Error = $"platform_not_supported: {action} needs Win32" };
        }

        var (ok, win32Error) = result.Value;
        var summary = ok ? null : $"win32_call_failed error={win32Error}";
        Receipt(caller, PowerResource, action, ok, summary, correlationId);
        return new SystemPowerActionResult { Success = ok, Error = summary };
    }

    // ---- 092: inspection / arrêt de processus ----

    public ProcessListResult ListProcesses(ProcessRole caller, string correlationId)
    {
        var decision = Authorize(caller, ProcessResource, "list", RiskLevel.Low, correlationId);
        if (!decision.Allowed)
            return new ProcessListResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        var items = ProcessControl.ListAll()
            .Select(p => new ProcessInfoItem { ProcessId = p.ProcessId, ProcessName = p.ProcessName, MainWindowTitle = p.MainWindowTitle, StartTimeUtc = p.StartTimeUtc })
            .ToList();

        Receipt(caller, ProcessResource, "list", true, $"count={items.Count}", correlationId);
        return new ProcessListResult { Success = true, Processes = items };
    }

    public ProcessActionResult TerminateProcess(ProcessRole caller, int processId, bool allowForce, string correlationId)
    {
        var decision = Authorize(caller, ProcessResource, "terminate", RiskLevel.High, correlationId);
        if (!decision.Allowed)
            return new ProcessActionResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        var (success, forced, error) = ProcessControl.TryClose(processId, allowForce, TimeSpan.FromSeconds(3));
        Receipt(caller, ProcessResource, "terminate", success, success ? (forced ? "forced" : "graceful") : error, correlationId);
        return new ProcessActionResult { Success = success, Forced = forced, Error = error };
    }

    // ---- partagé ----

    private PolicyDecision Authorize(ProcessRole caller, string resource, string action, RiskLevel risk, string correlationId)
    {
        var decision = _policy.Evaluate(new PolicyRequest { Subject = caller, Resource = resource, Action = action, Risk = risk }, correlationId);
        _auditLog.AppendPolicyDecision(correlationId, caller, resource, action, decision.Allowed, decision.Reason);
        return decision;
    }

    private void Receipt(ProcessRole caller, string resource, string action, bool success, string? summary, string correlationId) =>
        _auditLog.AppendActionReceipt(correlationId, caller, resource, action, success, summary);
}
