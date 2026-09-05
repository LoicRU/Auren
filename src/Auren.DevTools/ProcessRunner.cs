using System.Diagnostics;

namespace Auren.DevTools;

internal static class ProcessRunner
{
    public static async Task<(int ExitCode, string Output, bool TimedOut)> RunAsync(
        string fileName, string arguments, string workingDirectory, TimeSpan timeout, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        using var process = Process.Start(psi) ?? throw new InvalidOperationException($"Failed to start {fileName} {arguments}");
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
            try { process.Kill(entireProcessTree: true); } catch { /* already gone */ }
            var partial = await SafeGetResult(stdoutTask) + await SafeGetResult(stderrTask);
            return (-1, partial, true);
        }

        var output = await stdoutTask + await stderrTask;
        return (process.ExitCode, output, false);
    }

    private static async Task<string> SafeGetResult(Task<string> task)
    {
        try { return await task; } catch { return ""; }
    }
}
