using System.Diagnostics;
using System.Runtime.Versioning;
using Auren.Contracts;

namespace Auren.Windows;

/// <summary>
/// Capacités 083-096 du manuel (contrôle natif Windows — capture d'écran
/// contrôlée, OCR, arbre d'accessibilité, redaction des zones privées,
/// fenêtre active, ouverture/fermeture/focus d'applications, gestion
/// fenêtres/multi-écrans, volume global, profils d'alimentation,
/// alimentation système, inspection/arrêt de processus, Privilege Broker,
/// Windows Hello, comportement Secure Desktop, multi-session). Point
/// d'entrée unique, même structure que FileGateway/EmailCalendarGateway :
/// autorisation Policy Engine par action avant tout appel réel, puis reçu
/// d'audit — jamais l'inverse.
///
/// Reste à faire (voir STATUS.md) : volume par application (089, pas
/// seulement global).
///
/// Sur un système non-Windows (l'environnement de développement), les méthodes qui dépendent
/// de Win32/COM/WinRT pur retournent un échec honnête
/// platform_not_supported plutôt que de planter ou de prétendre avoir
/// réussi. Lister/fermer/terminer un processus repose sur
/// System.Diagnostics.Process — réellement cross-platform dans .NET — et
/// fonctionne donc pour de vrai ici aussi, pas seulement sur Windows.
/// </summary>
public sealed class WindowsNativeGateway
{
    private readonly PolicyEngine _policy;
    private readonly AuditLog _auditLog;
    private readonly bool _isWindows;

    private const string WindowResource = "windows:window";
    private const string DisplayResource = "windows:display";
    private const string VolumeResource = "windows:volume";
    private const string PowerResource = "windows:power";
    private const string ProcessResource = "windows:process";
    private const string PrivilegeBrokerResource = "windows:privilege_broker";
    private const string HelloResource = "windows:hello";
    private const string DesktopResource = "windows:desktop";
    private const string MultiSessionResource = "windows:session";
    private const string ScreenResource = "windows:screen";
    private const string VisionResource = "windows:vision";
    private const string AccessibilityResource = "windows:accessibility";

    /// <param name="isWindowsOverride">
    /// Test-only. Leave null in production — it defaults to the real
    /// OperatingSystem.IsWindows(). Forcing it to true on a non-Windows
    /// machine does NOT simulate Windows: the underlying P/Invoke calls
    /// will genuinely try to resolve user32.dll/powrprof.dll/advapi32.dll
    /// and throw DllNotFoundException, uncaught. Only ever pass true here
    /// when actually running on Windows (e.g. to bypass a CI runner's own
    /// OS detection); tests on this Linux dev environment must only exercise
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

    // ---- 088: gestion fenêtres et multi-écrans ----

    public WindowListResult ListWindows(ProcessRole caller, string correlationId)
    {
        var decision = Authorize(caller, DisplayResource, "list_windows", RiskLevel.Low, correlationId);
        if (!decision.Allowed)
            return new WindowListResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, DisplayResource, "list_windows", false, "platform_not_supported", correlationId);
            return new WindowListResult { Success = false, Error = "platform_not_supported: window enumeration needs Win32 (EnumWindows)" };
        }

        var items = WindowManagementInterop.ListWindows()
            .Select(w => new WindowInfo { ProcessId = w.ProcessId, Title = w.Title, IsVisible = w.Visible, Left = w.Left, Top = w.Top, Width = w.Width, Height = w.Height })
            .ToList();

        Receipt(caller, DisplayResource, "list_windows", true, $"count={items.Count}", correlationId);
        return new WindowListResult { Success = true, Windows = items };
    }

    public MonitorListResult ListMonitors(ProcessRole caller, string correlationId)
    {
        var decision = Authorize(caller, DisplayResource, "list_monitors", RiskLevel.Low, correlationId);
        if (!decision.Allowed)
            return new MonitorListResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, DisplayResource, "list_monitors", false, "platform_not_supported", correlationId);
            return new MonitorListResult { Success = false, Error = "platform_not_supported: monitor enumeration needs Win32 (EnumDisplayMonitors)" };
        }

        var items = WindowManagementInterop.ListMonitors()
            .Select((m, i) => new MonitorInfo { Index = i, IsPrimary = m.IsPrimary, Left = m.Left, Top = m.Top, Width = m.Width, Height = m.Height })
            .ToList();

        Receipt(caller, DisplayResource, "list_monitors", true, $"count={items.Count}", correlationId);
        return new MonitorListResult { Success = true, Monitors = items };
    }

    public WindowMoveResult MoveApplicationWindow(ProcessRole caller, int processId, int x, int y, int width, int height, string correlationId)
    {
        var decision = Authorize(caller, DisplayResource, "move_window", RiskLevel.Medium, correlationId);
        if (!decision.Allowed)
            return new WindowMoveResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, DisplayResource, "move_window", false, "platform_not_supported", correlationId);
            return new WindowMoveResult { Success = false, Error = "platform_not_supported: moving a window needs Win32 (MoveWindow)" };
        }

        try
        {
            using var proc = Process.GetProcessById(processId);
            var handle = proc.MainWindowHandle;
            if (handle == IntPtr.Zero)
            {
                Receipt(caller, DisplayResource, "move_window", false, "no_main_window", correlationId);
                return new WindowMoveResult { Success = false, Error = "no_main_window" };
            }

            var ok = WindowManagementInterop.MoveAndResize(handle, x, y, width, height);
            Receipt(caller, DisplayResource, "move_window", ok, ok ? $"x={x} y={y} w={width} h={height}" : "move_window_failed", correlationId);
            return new WindowMoveResult { Success = ok, Error = ok ? null : "move_window_failed" };
        }
        catch (ArgumentException)
        {
            Receipt(caller, DisplayResource, "move_window", false, "process_not_found", correlationId);
            return new WindowMoveResult { Success = false, Error = "process_not_found" };
        }
    }

    // ---- 089: volume global ----

    public VolumeResult GetMasterVolume(ProcessRole caller, string correlationId)
    {
        var decision = Authorize(caller, VolumeResource, "get", RiskLevel.Low, correlationId);
        if (!decision.Allowed)
            return new VolumeResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, VolumeResource, "get", false, "platform_not_supported", correlationId);
            return new VolumeResult { Success = false, Error = "platform_not_supported: volume control needs the Core Audio COM API" };
        }

        try
        {
            var (level, muted) = MasterVolumeInterop.GetMaster();
            Receipt(caller, VolumeResource, "get", true, $"level={level:F2} muted={muted}", correlationId);
            return new VolumeResult { Success = true, Level = level, Muted = muted };
        }
        catch (Exception ex)
        {
            Receipt(caller, VolumeResource, "get", false, ex.Message, correlationId);
            return new VolumeResult { Success = false, Error = $"core_audio_error: {ex.Message}" };
        }
    }

    public VolumeResult SetMasterVolume(ProcessRole caller, float level, string correlationId)
    {
        var decision = Authorize(caller, VolumeResource, "set", RiskLevel.Medium, correlationId);
        if (!decision.Allowed)
            return new VolumeResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, VolumeResource, "set", false, "platform_not_supported", correlationId);
            return new VolumeResult { Success = false, Error = "platform_not_supported: volume control needs the Core Audio COM API" };
        }

        try
        {
            var clamped = Math.Clamp(level, 0f, 1f);
            var ok = MasterVolumeInterop.SetMasterLevel(clamped);
            Receipt(caller, VolumeResource, "set", ok, ok ? $"level={clamped:F2}" : "set_failed", correlationId);
            return new VolumeResult { Success = ok, Level = ok ? clamped : null, Error = ok ? null : "set_failed" };
        }
        catch (Exception ex)
        {
            Receipt(caller, VolumeResource, "set", false, ex.Message, correlationId);
            return new VolumeResult { Success = false, Error = $"core_audio_error: {ex.Message}" };
        }
    }

    public VolumeResult SetMasterMute(ProcessRole caller, bool mute, string correlationId)
    {
        var decision = Authorize(caller, VolumeResource, "mute", RiskLevel.Low, correlationId);
        if (!decision.Allowed)
            return new VolumeResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, VolumeResource, "mute", false, "platform_not_supported", correlationId);
            return new VolumeResult { Success = false, Error = "platform_not_supported: volume control needs the Core Audio COM API" };
        }

        try
        {
            var ok = MasterVolumeInterop.SetMasterMute(mute);
            Receipt(caller, VolumeResource, "mute", ok, ok ? $"muted={mute}" : "set_failed", correlationId);
            return new VolumeResult { Success = ok, Muted = ok ? mute : null, Error = ok ? null : "set_failed" };
        }
        catch (Exception ex)
        {
            Receipt(caller, VolumeResource, "mute", false, ex.Message, correlationId);
            return new VolumeResult { Success = false, Error = $"core_audio_error: {ex.Message}" };
        }
    }

    // ---- 089: volume par application ----

    public AudioSessionListResult ListAudioSessions(ProcessRole caller, string correlationId)
    {
        var decision = Authorize(caller, VolumeResource, "list_sessions", RiskLevel.Low, correlationId);
        if (!decision.Allowed)
            return new AudioSessionListResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, VolumeResource, "list_sessions", false, "platform_not_supported", correlationId);
            return new AudioSessionListResult { Success = false, Error = "platform_not_supported: per-app volume needs the Core Audio session COM API" };
        }

        try
        {
            var items = PerAppVolumeInterop.ListSessions()
                .Select(s =>
                {
                    string? name = null;
                    try { name = Process.GetProcessById(s.ProcessId).ProcessName; }
                    catch { /* exited between enumeration and lookup — still report the session */ }
                    return new AudioSessionInfo { ProcessId = s.ProcessId, ProcessName = name, Level = s.Level, Muted = s.Muted };
                })
                .ToList();

            Receipt(caller, VolumeResource, "list_sessions", true, $"count={items.Count}", correlationId);
            return new AudioSessionListResult { Success = true, Sessions = items };
        }
        catch (Exception ex)
        {
            Receipt(caller, VolumeResource, "list_sessions", false, ex.Message, correlationId);
            return new AudioSessionListResult { Success = false, Error = $"core_audio_error: {ex.Message}" };
        }
    }

    public VolumeResult SetSessionVolume(ProcessRole caller, int processId, float level, string correlationId)
    {
        var decision = Authorize(caller, VolumeResource, "set_session", RiskLevel.Medium, correlationId);
        if (!decision.Allowed)
            return new VolumeResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, VolumeResource, "set_session", false, "platform_not_supported", correlationId);
            return new VolumeResult { Success = false, Error = "platform_not_supported: per-app volume needs the Core Audio session COM API" };
        }

        try
        {
            var clamped = Math.Clamp(level, 0f, 1f);
            var (found, ok) = PerAppVolumeInterop.SetSessionVolume(processId, clamped);
            if (!found)
            {
                Receipt(caller, VolumeResource, "set_session", false, "session_not_found", correlationId);
                return new VolumeResult { Success = false, ProcessId = processId, Error = "session_not_found" };
            }

            Receipt(caller, VolumeResource, "set_session", ok, ok ? $"pid={processId} level={clamped:F2}" : "set_failed", correlationId);
            return new VolumeResult { Success = ok, ProcessId = processId, Level = ok ? clamped : null, Error = ok ? null : "set_failed" };
        }
        catch (Exception ex)
        {
            Receipt(caller, VolumeResource, "set_session", false, ex.Message, correlationId);
            return new VolumeResult { Success = false, ProcessId = processId, Error = $"core_audio_error: {ex.Message}" };
        }
    }

    public VolumeResult SetSessionMute(ProcessRole caller, int processId, bool mute, string correlationId)
    {
        var decision = Authorize(caller, VolumeResource, "mute_session", RiskLevel.Low, correlationId);
        if (!decision.Allowed)
            return new VolumeResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, VolumeResource, "mute_session", false, "platform_not_supported", correlationId);
            return new VolumeResult { Success = false, Error = "platform_not_supported: per-app volume needs the Core Audio session COM API" };
        }

        try
        {
            var (found, ok) = PerAppVolumeInterop.SetSessionMute(processId, mute);
            if (!found)
            {
                Receipt(caller, VolumeResource, "mute_session", false, "session_not_found", correlationId);
                return new VolumeResult { Success = false, ProcessId = processId, Error = "session_not_found" };
            }

            Receipt(caller, VolumeResource, "mute_session", ok, ok ? $"pid={processId} muted={mute}" : "set_failed", correlationId);
            return new VolumeResult { Success = ok, ProcessId = processId, Muted = ok ? mute : null, Error = ok ? null : "set_failed" };
        }
        catch (Exception ex)
        {
            Receipt(caller, VolumeResource, "mute_session", false, ex.Message, correlationId);
            return new VolumeResult { Success = false, ProcessId = processId, Error = $"core_audio_error: {ex.Message}" };
        }
    }

    // ---- 090: profils d'alimentation ----

    public PowerProfileResult SetPowerProfile(ProcessRole caller, PowerProfile profile, string correlationId)
    {
        var decision = Authorize(caller, PowerResource, "set_profile", RiskLevel.Medium, correlationId);
        if (!decision.Allowed)
            return new PowerProfileResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, PowerResource, "set_profile", false, "platform_not_supported", correlationId);
            return new PowerProfileResult { Success = false, Error = "platform_not_supported: power profile needs powrprof.dll" };
        }

        var (ok, win32Error) = PowerProfileInterop.SetProfile(profile);
        var summary = ok ? $"profile={profile}" : $"win32_call_failed error={win32Error}";
        Receipt(caller, PowerResource, "set_profile", ok, summary, correlationId);
        return new PowerProfileResult { Success = ok, Profile = ok ? profile : null, Error = ok ? null : summary };
    }

    public PowerProfileResult GetPowerProfile(ProcessRole caller, string correlationId)
    {
        var decision = Authorize(caller, PowerResource, "get_profile", RiskLevel.Low, correlationId);
        if (!decision.Allowed)
            return new PowerProfileResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, PowerResource, "get_profile", false, "platform_not_supported", correlationId);
            return new PowerProfileResult { Success = false, Error = "platform_not_supported: power profile needs powrprof.dll" };
        }

        var (ok, profile, win32Error) = PowerProfileInterop.GetActiveProfile();
        var summary = ok ? $"profile={(profile is null ? "custom/unknown" : profile.ToString())}" : $"win32_call_failed error={win32Error}";
        Receipt(caller, PowerResource, "get_profile", ok, summary, correlationId);
        return new PowerProfileResult { Success = ok, Profile = profile, Error = ok ? null : summary };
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

    // ---- 093: Privilege Broker ----

    public PrivilegeActionResult RunElevated(ProcessRole caller, string executablePath, string arguments, string correlationId)
    {
        var decision = Authorize(caller, PrivilegeBrokerResource, "elevate", RiskLevel.High, correlationId);
        if (!decision.Allowed)
            return new PrivilegeActionResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, PrivilegeBrokerResource, "elevate", false, "platform_not_supported", correlationId);
            return new PrivilegeActionResult { Success = false, Error = "platform_not_supported: elevation needs the Windows UAC broker" };
        }

        var (ok, exitCode, error) = PrivilegeBrokerInterop.RunElevated(executablePath, arguments, TimeSpan.FromSeconds(120));
        Receipt(caller, PrivilegeBrokerResource, "elevate", ok, ok ? $"exitCode={exitCode}" : error, correlationId);
        return new PrivilegeActionResult { Success = ok, ExitCode = exitCode, Error = error };
    }

    // ---- 094: Windows Hello ----

    public WindowsHelloResultInfo RequestSensitiveActionVerification(ProcessRole caller, string message, string correlationId)
    {
        var decision = Authorize(caller, HelloResource, "verify", RiskLevel.High, correlationId);
        if (!decision.Allowed)
            return new WindowsHelloResultInfo { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, HelloResource, "verify", false, "platform_not_supported", correlationId);
            return new WindowsHelloResultInfo { Success = false, Error = "platform_not_supported: Windows Hello needs Windows.Security.Credentials.UI" };
        }

        var (ok, result, error) = WindowsHelloInterop.RequestVerification(message, TimeSpan.FromSeconds(60));
        Receipt(caller, HelloResource, "verify", ok, ok ? $"result={result}" : error, correlationId);
        return new WindowsHelloResultInfo { Success = ok, Result = result, Error = error };
    }

    // ---- 095: état du bureau interactif (Secure Desktop / écran verrouillé) ----

    public DesktopStateResult GetDesktopState(ProcessRole caller, string correlationId)
    {
        var decision = Authorize(caller, DesktopResource, "get_state", RiskLevel.Low, correlationId);
        if (!decision.Allowed)
            return new DesktopStateResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, DesktopResource, "get_state", false, "platform_not_supported", correlationId);
            return new DesktopStateResult { Success = false, Error = "platform_not_supported: desktop state needs Win32 (OpenInputDesktop)" };
        }

        var (ok, name, secure, error) = DesktopStateInterop.GetInteractiveDesktopState();
        Receipt(caller, DesktopResource, "get_state", ok, ok ? $"desktop={name ?? "(secure)"} secureOrLocked={secure}" : error, correlationId);
        return new DesktopStateResult { Success = ok, DesktopName = name, IsSecureOrLocked = ok ? secure : null, Error = error };
    }

    // ---- 096: multi-session Windows ----

    public SessionListResult ListSessions(ProcessRole caller, string correlationId)
    {
        var decision = Authorize(caller, MultiSessionResource, "list", RiskLevel.Low, correlationId);
        if (!decision.Allowed)
            return new SessionListResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, MultiSessionResource, "list", false, "platform_not_supported", correlationId);
            return new SessionListResult { Success = false, Error = "platform_not_supported: session enumeration needs the Terminal Services API" };
        }

        try
        {
            var items = MultiSessionInterop.ListSessions()
                .Select(s => new SessionInfo { SessionId = s.SessionId, StationName = s.StationName, State = s.State, UserName = s.UserName })
                .ToList();

            Receipt(caller, MultiSessionResource, "list", true, $"count={items.Count}", correlationId);
            return new SessionListResult { Success = true, Sessions = items };
        }
        catch (Exception ex)
        {
            Receipt(caller, MultiSessionResource, "list", false, ex.Message, correlationId);
            return new SessionListResult { Success = false, Error = $"wts_error: {ex.Message}" };
        }
    }

    // ---- 083: capture d'écran contrôlée (085: redaction des zones privées appliquée en même temps) ----

    public ScreenCaptureResult CaptureFullScreen(ProcessRole caller, string correlationId)
    {
        var decision = Authorize(caller, ScreenResource, "capture_full", RiskLevel.High, correlationId);
        if (!decision.Allowed)
            return new ScreenCaptureResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, ScreenResource, "capture_full", false, "platform_not_supported", correlationId);
            return new ScreenCaptureResult { Success = false, Error = "platform_not_supported: screen capture needs GDI (BitBlt)" };
        }

        // Jamais de capture pendant un prompt UAC/écran verrouillé — même
        // esprit que l'interdiction de simuler des clics sur le Secure
        // Desktop (095), étendue naturellement à "jamais le regarder non plus".
        var (desktopOk, _, secureOrLocked, desktopError) = DesktopStateInterop.GetInteractiveDesktopState();
        if (!desktopOk)
        {
            Receipt(caller, ScreenResource, "capture_full", false, desktopError, correlationId);
            return new ScreenCaptureResult { Success = false, Error = desktopError };
        }
        if (secureOrLocked)
        {
            Receipt(caller, ScreenResource, "capture_full", false, "secure_desktop_active", correlationId);
            return new ScreenCaptureResult { Success = false, Error = "secure_desktop_active: refusing to capture the lock screen or a UAC prompt" };
        }

        var (ok, left, top, width, height, pixels, error) = ScreenCaptureInterop.CaptureVirtualScreen();
        if (!ok || pixels is null)
        {
            Receipt(caller, ScreenResource, "capture_full", false, error, correlationId);
            return new ScreenCaptureResult { Success = false, Error = error };
        }

        var windows = WindowManagementInterop.ListWindows();
        var redactedCount = ScreenPrivacyGuard.RedactPrivateWindows(
            pixels, width, height, left, top,
            windows.Select(w => (w.Title, w.Left, w.Top, w.Width, w.Height)).ToList());

        var bmp = BmpEncoder.Encode(width, height, pixels);
        Receipt(caller, ScreenResource, "capture_full", true, $"{width}x{height} redacted={redactedCount}", correlationId);
        return new ScreenCaptureResult { Success = true, Width = width, Height = height, Bmp = bmp, RedactedRegionCount = redactedCount };
    }

    public ScreenCaptureResult CaptureActiveWindow(ProcessRole caller, string correlationId)
    {
        var decision = Authorize(caller, ScreenResource, "capture_active_window", RiskLevel.High, correlationId);
        if (!decision.Allowed)
            return new ScreenCaptureResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, ScreenResource, "capture_active_window", false, "platform_not_supported", correlationId);
            return new ScreenCaptureResult { Success = false, Error = "platform_not_supported: screen capture needs GDI (PrintWindow)" };
        }

        var (desktopOk, _, secureOrLocked, desktopError) = DesktopStateInterop.GetInteractiveDesktopState();
        if (!desktopOk)
        {
            Receipt(caller, ScreenResource, "capture_active_window", false, desktopError, correlationId);
            return new ScreenCaptureResult { Success = false, Error = desktopError };
        }
        if (secureOrLocked)
        {
            Receipt(caller, ScreenResource, "capture_active_window", false, "secure_desktop_active", correlationId);
            return new ScreenCaptureResult { Success = false, Error = "secure_desktop_active: refusing to capture the lock screen or a UAC prompt" };
        }

        var (title, processId) = WindowInterop.GetActive();
        if (processId == 0)
        {
            Receipt(caller, ScreenResource, "capture_active_window", false, "no_foreground_window", correlationId);
            return new ScreenCaptureResult { Success = false, Error = "no_foreground_window" };
        }

        // Refus total, pas un simple noircissement partiel : la fenêtre
        // CIBLE elle-même ne doit jamais être capturée si son titre
        // correspond au motif privé (085).
        if (ScreenPrivacyGuard.IsPrivate(title))
        {
            Receipt(caller, ScreenResource, "capture_active_window", false, "refused_private_window", correlationId);
            return new ScreenCaptureResult { Success = false, Error = "refused_private_window: the active window's title matches the private denylist" };
        }

        IntPtr handle;
        try { handle = Process.GetProcessById(processId).MainWindowHandle; }
        catch (ArgumentException)
        {
            Receipt(caller, ScreenResource, "capture_active_window", false, "process_not_found", correlationId);
            return new ScreenCaptureResult { Success = false, Error = "process_not_found" };
        }

        if (handle == IntPtr.Zero)
        {
            Receipt(caller, ScreenResource, "capture_active_window", false, "no_main_window", correlationId);
            return new ScreenCaptureResult { Success = false, Error = "no_main_window" };
        }

        var (ok, width, height, pixels, error) = ScreenCaptureInterop.CaptureWindow(handle);
        if (!ok || pixels is null)
        {
            Receipt(caller, ScreenResource, "capture_active_window", false, error, correlationId);
            return new ScreenCaptureResult { Success = false, Error = error };
        }

        var bmp = BmpEncoder.Encode(width, height, pixels);
        Receipt(caller, ScreenResource, "capture_active_window", true, $"{width}x{height}", correlationId);
        return new ScreenCaptureResult { Success = true, Width = width, Height = height, Bmp = bmp, RedactedRegionCount = 0 };
    }

    // ---- 084: OCR ----

    public OcrTextResult RecognizeText(ProcessRole caller, string imagePath, string correlationId)
    {
        var decision = Authorize(caller, VisionResource, "ocr", RiskLevel.High, correlationId);
        if (!decision.Allowed)
            return new OcrTextResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, VisionResource, "ocr", false, "platform_not_supported", correlationId);
            return new OcrTextResult { Success = false, Error = "platform_not_supported: OCR needs Windows.Media.Ocr" };
        }

        var (ok, fullText, lines, error) = WindowsOcrInterop.RecognizeText(imagePath, TimeSpan.FromSeconds(30));
        var summary = ok ? $"lines={lines?.Count ?? 0}" : error;
        Receipt(caller, VisionResource, "ocr", ok, summary, correlationId);
        return new OcrTextResult
        {
            Success = ok,
            FullText = fullText,
            Lines = lines?.Select(l => new OcrLine { Text = l.Text, X = l.X, Y = l.Y, Width = l.Width, Height = l.Height }).ToList(),
            Error = ok ? null : error,
        };
    }

    // ---- 084: arbre d'accessibilité ----

    public AccessibilityTreeResult GetAccessibilityTree(ProcessRole caller, int processId, int maxDepth, string correlationId)
    {
        var decision = Authorize(caller, AccessibilityResource, "get_tree", RiskLevel.High, correlationId);
        if (!decision.Allowed)
            return new AccessibilityTreeResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!IsWindowsPlatform)
        {
            Receipt(caller, AccessibilityResource, "get_tree", false, "platform_not_supported", correlationId);
            return new AccessibilityTreeResult { Success = false, Error = "platform_not_supported: the accessibility tree needs UI Automation" };
        }

        var (ok, dto, error) = WindowsAccessibilityInterop.GetTree(processId, maxDepth, TimeSpan.FromSeconds(30));
        Receipt(caller, AccessibilityResource, "get_tree", ok, ok ? $"root={dto?.Name}" : error, correlationId);
        return new AccessibilityTreeResult { Success = ok, Root = ok ? ToAccessibilityNode(dto!) : null, Error = ok ? null : error };
    }

    [SupportedOSPlatform("windows")]
    private static AccessibilityNode ToAccessibilityNode(WindowsAccessibilityInterop.AccessibilityNodeDto dto) => new()
    {
        Name = dto.Name ?? string.Empty,
        ControlType = dto.ControlType ?? string.Empty,
        X = dto.X,
        Y = dto.Y,
        Width = dto.Width,
        Height = dto.Height,
        Children = dto.Children?.Select(ToAccessibilityNode).ToList(),
    };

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
