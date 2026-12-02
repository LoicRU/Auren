using Auren.Contracts.Platform;

namespace Auren.Windows;

/// <summary>
/// Capacité 325 (Cross-platform Acceptance Harness) côté adapter Windows,
/// et source de la capacité 322 (Platform Support Matrix) pour ce seul
/// adapter — les adapters macOS/Linux/Android/iOS (310-313 du manuel)
/// n'existent pas dans ce dépôt, donc n'apparaissent pas dans le
/// registre ci-dessous.
///
/// Le registre déclare, pour chaque (capacité, ressource) exposée par
/// WindowsNativeGateway, si elle dépend réellement de Win32/COM/WinRT
/// (PlatformGated=true, donc Supported suit OperatingSystem.IsWindows())
/// ou si elle repose sur du code authentiquement cross-platform
/// (PlatformGated=false, donc Supported=true partout) — vérifié en lisant
/// WindowsNativeGateway ligne par ligne, pas deviné depuis les noms.
/// Trois cas PlatformGated=false existent aujourd'hui : 087 (ouverture et
/// fermeture d'application, System.Diagnostics.Process), 092 (inspection
/// et arrêt de processus, même raison) et 085 (redaction, calcul pur sur
/// un buffer de pixels déjà en mémoire, ScreenPrivacyGuard) — les trois
/// sont déjà testés pour de vrai dans l'environnement de développement Linux, pas seulement
/// vérifiés via platform_not_supported comme le reste du groupe 083-096.
/// </summary>
public static class PlatformSupportMatrixBuilder
{
    private sealed record Entry(int CapabilityNumber, string Name, string Resource, bool PlatformGated, string GatedReason, string CrossPlatformReason);

    private static readonly Entry[] Registry =
    [
        new(83, "Capture d'écran contrôlée", "windows:screen", true,
            "platform_not_supported: screen capture needs GDI (BitBlt/PrintWindow)", ""),
        new(84, "OCR (texte depuis pixels)", "windows:vision", true,
            "platform_not_supported: OCR delegates to Windows.Media.Ocr via PowerShell", ""),
        new(84, "Arbre d'accessibilité", "windows:accessibility", true,
            "platform_not_supported: needs UIAutomationClient via PowerShell", ""),
        new(85, "Redaction des zones privées", "windows:screen (guard intégré)", false,
            "", "pure pixel-buffer computation (ScreenPrivacyGuard), no Win32/COM dependency — only meaningful combined with a real 083 capture, but the redaction logic itself runs identically on every OS"),
        new(86, "Fenêtre active", "windows:window (get_active)", true,
            "platform_not_supported: needs Win32 GetForegroundWindow", ""),
        new(87, "Ouverture et fermeture d'application", "windows:window (open, close)", false,
            "", "System.Diagnostics.Process.Start / CloseMainWindow — genuinely cross-platform in .NET"),
        new(87, "Focus d'application", "windows:window (focus)", true,
            "platform_not_supported: needs Win32 SetForegroundWindow", ""),
        new(88, "Gestion fenêtres et multi-écrans", "windows:display", true,
            "platform_not_supported: needs Win32 EnumWindows/EnumDisplayMonitors", ""),
        new(89, "Volume (global et par application)", "windows:volume", true,
            "platform_not_supported: needs the Core Audio COM API", ""),
        new(90, "Profils d'alimentation", "windows:power (profile)", true,
            "platform_not_supported: needs powrprof.dll", ""),
        new(91, "Lock/Sleep/Restart/Shutdown", "windows:power (system)", true,
            "platform_not_supported: needs Win32 LockWorkStation/ExitWindowsEx", ""),
        new(92, "Inspection et arrêt de processus", "windows:process", false,
            "", "System.Diagnostics.Process — genuinely cross-platform in .NET"),
        new(93, "Privilege Broker (UAC)", "windows:privilege_broker", true,
            "platform_not_supported: needs the Windows UAC broker", ""),
        new(94, "Windows Hello", "windows:hello", true,
            "platform_not_supported: needs Windows.Security.Credentials.UI", ""),
        new(95, "État Secure Desktop", "windows:desktop", true,
            "platform_not_supported: needs Win32 OpenInputDesktop", ""),
        new(96, "Multi-session", "windows:session", true,
            "platform_not_supported: needs the Terminal Services API", ""),
    ];

    /// <param name="isWindowsOverride">
    /// Test-only, même convention que WindowsNativeGateway — laisser null
    /// en production, ça retombe sur le vrai OperatingSystem.IsWindows().
    /// </param>
    public static PlatformSupportMatrixReport Build(bool? isWindowsOverride = null)
    {
        var isWindows = isWindowsOverride ?? OperatingSystem.IsWindows();

        var entries = Registry
            .Select(e => new PlatformCapabilityStatus
            {
                CapabilityNumber = e.CapabilityNumber,
                Name = e.Name,
                Resource = e.Resource,
                Supported = e.PlatformGated ? isWindows : true,
                Reason = e.PlatformGated
                    ? (isWindows ? "runs via real Win32/COM/WinRT on this machine" : e.GatedReason)
                    : e.CrossPlatformReason,
            })
            .ToList();

        return new PlatformSupportMatrixReport
        {
            SchemaVersion = PlatformSupportMatrixReport.CurrentSchemaVersion,
            GeneratedAtUtc = DateTimeOffset.UtcNow,
            Adapter = "Windows (capacité 309)",
            OperatingSystemDescription = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            Entries = entries,
        };
    }
}
