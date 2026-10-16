using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;

namespace Auren.Windows;

/// <summary>
/// Capacité 093 (Privilege Broker pour actions administrateur). Le
/// manuel est explicite : "pas de privilège admin permanent ; élévation
/// ponctuelle via broker". Mécanisme : <c>Process.Start</c> avec
/// <c>Verb = "runas"</c> — déclenche le vrai prompt UAC Windows pour
/// l'exécutable précis demandé, dans son propre process élevé ; AUREN
/// lui-même ne tourne jamais en admin. Le refus de l'utilisateur sur le
/// prompt UAC (clic sur "Non") remonte comme un Win32Exception avec le
/// code ERROR_CANCELLED (1223) — traité comme un refus propre, jamais
/// une exception qui plante l'appelant.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class PrivilegeBrokerInterop
{
    private const int ErrorCancelled = 1223;

    public static (bool Success, int? ExitCode, string? Error) RunElevated(string executablePath, string arguments, TimeSpan timeout)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = executablePath,
                Arguments = arguments,
                UseShellExecute = true,
                Verb = "runas"
            };

            using var process = Process.Start(psi);
            if (process is null)
                return (false, null, "process_did_not_start");

            if (!process.WaitForExit((int)timeout.TotalMilliseconds))
            {
                try { process.Kill(entireProcessTree: true); } catch { /* already gone */ }
                return (false, null, "timed_out");
            }

            return (true, process.ExitCode, null);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return (false, null, "elevation_declined");
        }
        catch (Exception ex)
        {
            return (false, null, $"privilege_broker_error: {ex.Message}");
        }
    }
}
