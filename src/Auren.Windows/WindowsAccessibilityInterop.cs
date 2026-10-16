using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Auren.Windows;

/// <summary>
/// Capacité 084, partie arbre d'accessibilité (lecture structurée d'une
/// fenêtre — rôles, textes, positions — préférable à l'OCR quand elle est
/// disponible : plus rapide, plus fiable, sans bruit de reconnaissance).
/// L'API réelle (<c>System.Windows.Automation</c> / COM IUIAutomation) a
/// deux chemins possibles : interop COM brut vers IUIAutomation (CLSID/IID
/// fixes, mais vtable d'environ 80 méthodes — risque d'erreur d'ordre bien
/// plus élevé que tout le reste de ce projet) ou déléguer à PowerShell qui
/// charge les assemblies .NET Desktop déjà présentes sur toute machine
/// Windows (<c>Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes</c>,
/// composant standard depuis .NET Framework/WPF, pas un ajout). Décision
/// prise le 2026-10-16 : PowerShell, même esprit que 094
/// (Windows Hello) et par la même occasion, aucune des ~80 méthodes à
/// deviner de mémoire.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsAccessibilityInterop
{
    private const string Script = """
        param([int]$ProcessId, [int]$MaxDepth)
        $ErrorActionPreference = 'Stop'
        try {
            Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes

            $proc = Get-Process -Id $ProcessId -ErrorAction Stop
            if ($proc.MainWindowHandle -eq [IntPtr]::Zero) {
                Write-Output "ERROR:no_main_window"
                exit 1
            }

            $root = [System.Windows.Automation.AutomationElement]::FromHandle($proc.MainWindowHandle)
            if ($null -eq $root) {
                Write-Output "ERROR:element_not_found"
                exit 1
            }

            function Walk($element, $depth) {
                $rect = $element.Current.BoundingRectangle
                $node = [PSCustomObject]@{
                    Name = $element.Current.Name
                    ControlType = $element.Current.ControlType.ProgrammaticName
                    X = [int]$rect.X; Y = [int]$rect.Y; Width = [int]$rect.Width; Height = [int]$rect.Height
                    Children = @()
                }
                if ($depth -lt $MaxDepth) {
                    $children = $element.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)
                    foreach ($child in $children) {
                        $node.Children += (Walk $child ($depth + 1))
                    }
                }
                return $node
            }

            $tree = Walk $root 0
            Write-Output "RESULT:$($tree | ConvertTo-Json -Compress -Depth 20)"
            exit 0
        }
        catch {
            Write-Output "ERROR:$($_.Exception.Message)"
            exit 1
        }
        """;

    public sealed record AccessibilityNodeDto(
        [property: JsonPropertyName("Name")] string? Name,
        [property: JsonPropertyName("ControlType")] string? ControlType,
        [property: JsonPropertyName("X")] int X,
        [property: JsonPropertyName("Y")] int Y,
        [property: JsonPropertyName("Width")] int Width,
        [property: JsonPropertyName("Height")] int Height,
        [property: JsonPropertyName("Children")] List<AccessibilityNodeDto>? Children);

    /// <param name="maxDepth">
    /// Bornée à [1, 6] avant l'appel — un arbre non borné sur une app
    /// complexe (navigateur, IDE) peut contenir des dizaines de milliers
    /// de nœuds et rendre l'appel PowerShell lui-même très lent.
    /// </param>
    public static (bool Success, AccessibilityNodeDto? Root, string? Error) GetTree(int processId, int maxDepth, TimeSpan timeout)
    {
        var clampedDepth = Math.Clamp(maxDepth, 1, 6);
        var scriptPath = Path.Combine(Path.GetTempPath(), $"auren-a11y-{Guid.NewGuid():N}.ps1");
        try
        {
            File.WriteAllText(scriptPath, Script);

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{scriptPath}\" -ProcessId {processId} -MaxDepth {clampedDepth}",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };

            using var process = Process.Start(psi);
            if (process is null)
                return (false, null, "powershell_did_not_start");

            // Lecture asynchrone démarrée avant WaitForExit, pas après —
            // sinon un arbre assez grand remplit le tampon du pipe stdout,
            // PowerShell bloque en écrivant et ne sort jamais (même bug
            // réel que l'OCR, voir WindowsOcrInterop).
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
            return (false, null, $"accessibility_error: {ex.Message}");
        }
        finally
        {
            try { File.Delete(scriptPath); } catch { /* best effort */ }
        }
    }

    private static (bool Success, AccessibilityNodeDto? Root, string? Error) ParseOutput(string output)
    {
        if (output.StartsWith("RESULT:", StringComparison.Ordinal))
        {
            var raw = output["RESULT:".Length..];
            try
            {
                var root = JsonSerializer.Deserialize<AccessibilityNodeDto>(raw);
                return root is null ? (false, null, "empty_accessibility_payload") : (true, root, null);
            }
            catch (JsonException ex)
            {
                return (false, null, $"malformed_accessibility_payload: {ex.Message}");
            }
        }

        if (output.StartsWith("ERROR:", StringComparison.Ordinal))
            return (false, null, output["ERROR:".Length..].Trim());

        return (false, null, string.IsNullOrEmpty(output) ? "no_output" : $"unexpected_output: {output}");
    }
}
