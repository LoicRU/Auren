using System.Diagnostics;

namespace Auren.Audio;

public sealed record SynthesisResult(bool Success, string? OutputWavPath, string? Error);

/// <summary>
/// Capacité TTS (034-051, "voix/audio") : un vrai process Piper local —
/// le texte est écrit sur stdin, le WAV est écrit directement sur disque
/// par Piper lui-même (<c>-f</c>), jamais passé en mémoire via la pipe,
/// pour ne pas réintroduire le risque de deadlock documenté ailleurs
/// dans ce projet avec des payloads qui dépassent le tampon du pipe OS.
/// </summary>
public static class PiperTtsEngine
{
    public static async Task<SynthesisResult> SynthesizeAsync(
        string binPath, string voicePath, string text, string outputWavPath, TimeSpan timeout, CancellationToken ct)
    {
        if (!File.Exists(binPath)) return new(false, null, "tts_not_configured: piper binary not found");
        if (!File.Exists(voicePath)) return new(false, null, "tts_not_configured: piper voice model not found");
        if (string.IsNullOrWhiteSpace(text)) return new(false, null, "empty_text");

        var outputDir = Path.GetDirectoryName(Path.GetFullPath(outputWavPath));
        if (outputDir is not null) Directory.CreateDirectory(outputDir);

        var psi = new ProcessStartInfo(binPath)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        psi.ArgumentList.Add("--model"); psi.ArgumentList.Add(voicePath);
        psi.ArgumentList.Add("--output_file"); psi.ArgumentList.Add(outputWavPath);
        psi.ArgumentList.Add("-q"); // quiet — nothing meaningful needed from stdout/stderr on success

        using var process = new Process { StartInfo = psi };
        try { process.Start(); }
        catch (Exception ex) { return new(false, null, $"tts_process_failed_to_start: {ex.Message}"); }

        // Drain stdout/stderr before WaitForExit (same deadlock lesson as
        // WhisperSttEngine) — Piper is quiet (-q) but this must hold
        // regardless of how much a given build actually logs.
        var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
        var stderrTask = process.StandardError.ReadToEndAsync(ct);

        await process.StandardInput.WriteLineAsync(text.AsMemory(), ct);
        process.StandardInput.Close();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* already exiting */ }
            return new(false, null, "tts_timeout");
        }

        var stderr = await stderrTask;
        _ = await stdoutTask;

        if (process.ExitCode != 0 || !File.Exists(outputWavPath))
            return new(false, null, $"tts_process_failed: exit={process.ExitCode} {stderr.Trim()}");

        return new(true, outputWavPath, null);
    }
}
