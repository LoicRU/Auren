using System.Diagnostics;

namespace Auren.Windows;

/// <summary>
/// Partagé par les capacités 087 (fermeture d'application) et 092
/// (inspection / arrêt sécurisé de processus) : tentative gracieuse
/// (CloseMainWindow, laisse le temps à l'application de se fermer
/// proprement) avant un Kill forcé, jamais l'inverse — "arrêt sécurisé"
/// au sens du manuel, pas juste un Kill immédiat.
///
/// Contrairement au reste de ce projet, cette classe n'est pas réservée
/// à Windows : System.Diagnostics.Process est réellement cross-platform
/// dans .NET, donc son comportement est testé pour de vrai dans l'environnement de développement Linux (process réel lancé, listé, terminé), pas seulement vérifié
/// via un chemin "platform_not_supported".
/// </summary>
internal static class ProcessControl
{
    public static (bool Success, bool Forced, string? Error) TryClose(int processId, bool allowForce, TimeSpan gracefulTimeout)
    {
        Process proc;
        try { proc = Process.GetProcessById(processId); }
        catch (ArgumentException) { return (false, false, "process_not_found"); }

        try
        {
            if (!proc.HasExited)
            {
                var askedToClose = false;
                try { askedToClose = proc.CloseMainWindow(); }
                catch { /* no main window (headless/console process) — fall through to force if allowed */ }

                if (askedToClose && proc.WaitForExit((int)gracefulTimeout.TotalMilliseconds))
                    return (true, false, null);
            }

            if (!allowForce)
                return (proc.HasExited, false, proc.HasExited ? null : "graceful_close_failed_and_force_not_allowed");

            if (!proc.HasExited)
            {
                proc.Kill();
                proc.WaitForExit(3000);
            }
            return (proc.HasExited, true, proc.HasExited ? null : "kill_did_not_confirm_exit");
        }
        catch (InvalidOperationException)
        {
            // Already exited between GetProcessById and here — the goal
            // (process no longer running) is met either way.
            return (true, false, null);
        }
        catch (Exception ex)
        {
            return (false, false, $"process_control_error: {ex.Message}");
        }
        finally
        {
            proc.Dispose();
        }
    }

    public static IReadOnlyList<(int ProcessId, string ProcessName, string? MainWindowTitle, DateTime? StartTimeUtc)> ListAll()
    {
        var list = new List<(int, string, string?, DateTime?)>();
        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                string? title = null;
                try { title = string.IsNullOrEmpty(proc.MainWindowTitle) ? null : proc.MainWindowTitle; }
                catch { /* no main window — expected for most processes */ }

                DateTime? start = null;
                try { start = proc.StartTime.ToUniversalTime(); }
                catch { /* denied for some system/other-user processes — expected, not an error */ }

                list.Add((proc.Id, proc.ProcessName, title, start));
            }
            catch
            {
                // Exited or became inaccessible between enumeration and
                // read — skip it rather than fail the whole listing.
            }
            finally
            {
                proc.Dispose();
            }
        }
        return list;
    }
}
