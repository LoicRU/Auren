using System.Diagnostics;
using System.Runtime.Versioning;

namespace Auren.Windows;

/// <summary>
/// Capacité 094 (Windows Hello pour validation sensible). L'API réelle
/// (<c>Windows.Security.Credentials.UI.UserConsentVerifier</c>) est une
/// classe WinRT, pas du COM classique — son interop brut exigerait de
/// deviner des GUID d'interfaces génériques (IAsyncOperation&lt;T&gt;
/// instancié) non vérifiables de mémoire avec confiance, bien plus
/// fragile que le reste de ce projet (COM classique à GUID fixes comme
/// Core Audio). Décision prise le 2026-10-16 : déléguer
/// l'appel WinRT à PowerShell via sa projection intégrée
/// (<c>ContentType=WindowsRuntime</c>, technique standard et documentée,
/// pas de GUID à deviner), plutôt que réimplémenter l'activation WinRT
/// en P/Invoke brut. Même esprit que <c>DevCommandRunner</c> (lancer un
/// process externe plutôt que réinventer une intégration fragile).
///
/// Jamais de donnée biométrique brute manipulée ici — seul le résultat
/// de la vérification (vérifié/refusé/indisponible/...) traverse la
/// frontière de process.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsHelloInterop
{
    private const string Script = """
        param([string]$Message)
        $ErrorActionPreference = 'Stop'
        try {
            Add-Type -AssemblyName System.Runtime.WindowsRuntime
            [Windows.Security.Credentials.UI.UserConsentVerifier,Windows.Security.Credentials.UI,ContentType=WindowsRuntime] | Out-Null
            [Windows.Security.Credentials.UI.UserConsentVerifierAvailability,Windows.Security.Credentials.UI,ContentType=WindowsRuntime] | Out-Null
            [Windows.Security.Credentials.UI.UserConsentVerificationResult,Windows.Security.Credentials.UI,ContentType=WindowsRuntime] | Out-Null

            Function Await($WinRtTask, $ResultType) {
                $asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
                    $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'
                })[0]
                $asTaskAsync = $asTask.MakeGenericMethod($ResultType)
                $netTask = $asTaskAsync.Invoke($null, @($WinRtTask))
                $netTask.Wait(-1) | Out-Null
                $netTask.Result
            }

            $availability = Await ([Windows.Security.Credentials.UI.UserConsentVerifier]::CheckAvailabilityAsync()) ([Windows.Security.Credentials.UI.UserConsentVerifierAvailability])
            if ($availability -ne 0) {
                Write-Output "UNAVAILABLE:$availability"
                exit 0
            }

            $result = Await ([Windows.Security.Credentials.UI.UserConsentVerifier]::RequestVerificationAsync($Message)) ([Windows.Security.Credentials.UI.UserConsentVerificationResult])
            Write-Output "RESULT:$result"
            exit 0
        }
        catch {
            Write-Output "ERROR:$($_.Exception.Message)"
            exit 1
        }
        """;

    public static (bool Success, WindowsHelloResult? Result, string? Error) RequestVerification(string message, TimeSpan timeout)
    {
        var scriptPath = Path.Combine(Path.GetTempPath(), $"auren-hello-{Guid.NewGuid():N}.ps1");
        try
        {
            File.WriteAllText(scriptPath, Script);

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{scriptPath}\" -Message \"{EscapeArg(message)}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };

            using var process = Process.Start(psi);
            if (process is null)
                return (false, null, "powershell_did_not_start");

            // Lecture asynchrone démarrée avant WaitForExit, pas après — la
            // sortie de ce script est minuscule donc ça ne mordait jamais
            // ici, mais c'est le même bug réel que l'OCR (voir
            // WindowsOcrInterop) : corrigé par cohérence, pas parce
            // qu'observé sur ce chemin précis.
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit((int)timeout.TotalMilliseconds))
            {
                try { process.Kill(entireProcessTree: true); } catch { /* already gone */ }
                return (false, null, "timed_out");
            }

            var output = stdoutTask.GetAwaiter().GetResult().Trim();
            return ParseOutput(output);
        }
        catch (Exception ex)
        {
            return (false, null, $"windows_hello_error: {ex.Message}");
        }
        finally
        {
            try { File.Delete(scriptPath); } catch { /* best effort */ }
        }
    }

    private static (bool Success, WindowsHelloResult? Result, string? Error) ParseOutput(string output)
    {
        if (output.StartsWith("RESULT:", StringComparison.Ordinal))
        {
            var raw = output["RESULT:".Length..].Trim();
            if (Enum.TryParse<WindowsHelloResult>(raw, ignoreCase: true, out var parsed))
                return (true, parsed, null);
            return (false, null, $"unrecognized_result: {raw}");
        }

        if (output.StartsWith("UNAVAILABLE:", StringComparison.Ordinal))
            return (false, null, $"unavailable: {output["UNAVAILABLE:".Length..].Trim()}");

        if (output.StartsWith("ERROR:", StringComparison.Ordinal))
            return (false, null, output["ERROR:".Length..].Trim());

        return (false, null, string.IsNullOrEmpty(output) ? "no_output" : $"unexpected_output: {output}");
    }

    private static string EscapeArg(string value) => value.Replace("\"", "`\"");
}
