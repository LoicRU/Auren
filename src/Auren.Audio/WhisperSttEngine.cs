using System.Diagnostics;

namespace Auren.Audio;

public sealed record TranscriptionResult(bool Success, string? Text, string? Error);

/// <summary>
/// Capacité STT (034-051, "voix/audio") : un vrai process whisper.cpp
/// (whisper-cli) local, shelled out exactement comme DevCommandRunner ou
/// l'interop PowerShell déjà dans ce projet — pas de SDK, pas d'appel
/// réseau. <c>-nt -np</c> (pas d'horodatage, pas de logs) fait que stdout
/// est le texte transcrit, rien d'autre — vérifié par exécution réelle,
/// pas deviné depuis la doc.
/// </summary>
public static class WhisperSttEngine
{
    public static async Task<TranscriptionResult> TranscribeAsync(
        string binPath, string modelPath, string audioPath, string language, TimeSpan timeout, CancellationToken ct)
    {
        if (!File.Exists(binPath)) return new(false, null, "stt_not_configured: whisper-cli binary not found");
        if (!File.Exists(modelPath)) return new(false, null, "stt_not_configured: whisper model not found");
        if (!File.Exists(audioPath)) return new(false, null, "audio_file_not_found");

        var psi = new ProcessStartInfo(binPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        psi.ArgumentList.Add("-m"); psi.ArgumentList.Add(modelPath);
        psi.ArgumentList.Add("-f"); psi.ArgumentList.Add(audioPath);
        psi.ArgumentList.Add("-l"); psi.ArgumentList.Add(language);
        psi.ArgumentList.Add("-nt"); // no timestamps
        psi.ArgumentList.Add("-np"); // no progress/info logs — stdout becomes plain transcript only

        using var process = new Process { StartInfo = psi };
        try { process.Start(); }
        catch (Exception ex) { return new(false, null, $"stt_process_failed_to_start: {ex.Message}"); }

        // Same lesson as the PowerShell-delegated interop deadlock
        // (STATUS.md, 2026-10-16): drain both streams BEFORE WaitForExit,
        // never after — a pipe nobody reads fills up and the process
        // blocks mid-write forever.
        var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
        var stderrTask = process.StandardError.ReadToEndAsync(ct);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* already exiting */ }
            return new(false, null, "stt_timeout");
        }

        var stdout = await stdoutTask;
        var stderr = await stderrTask;

        if (process.ExitCode != 0)
            return new(false, null, $"stt_process_failed: exit={process.ExitCode} {stderr.Trim()}");

        return new(true, stdout.Trim(), null);
    }
}
