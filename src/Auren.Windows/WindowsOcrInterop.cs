using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Auren.Windows;

/// <summary>
/// Capacité 084, partie OCR (vision écran quand l'arbre d'accessibilité
/// n'est pas disponible — jeux, apps à rendu personnalisé, images). Même
/// décision que 094 (Windows Hello) : <c>Windows.Media.Ocr.OcrEngine</c>
/// est WinRT, pas du COM classique — délégué à PowerShell via sa
/// projection intégrée plutôt que deviner des GUID d'interfaces
/// génériques (IAsyncOperation&lt;T&gt;). Même helper "Await" que
/// <see cref="WindowsHelloInterop"/>, même convention de sortie
/// RESULT:/UNAVAILABLE:/ERROR:.
///
/// Prend un chemin de fichier image déjà écrit sur disque (typiquement
/// le BMP produit par <see cref="ScreenCaptureInterop.EncodeBmp"/>) —
/// cette classe ne capture rien elle-même.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsOcrInterop
{
    private const string Script = """
        param([string]$ImagePath)
        $ErrorActionPreference = 'Stop'
        try {
            Add-Type -AssemblyName System.Runtime.WindowsRuntime
            [Windows.Media.Ocr.OcrEngine,Windows.Media.Ocr,ContentType=WindowsRuntime] | Out-Null
            [Windows.Storage.StorageFile,Windows.Storage,ContentType=WindowsRuntime] | Out-Null
            [Windows.Storage.FileAccessMode,Windows.Storage,ContentType=WindowsRuntime] | Out-Null
            [Windows.Graphics.Imaging.BitmapDecoder,Windows.Graphics.Imaging,ContentType=WindowsRuntime] | Out-Null

            Function Await($WinRtTask, $ResultType) {
                $asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
                    $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'
                })[0]
                $asTaskAsync = $asTask.MakeGenericMethod($ResultType)
                $netTask = $asTaskAsync.Invoke($null, @($WinRtTask))
                $netTask.Wait(-1) | Out-Null
                $netTask.Result
            }

            $file = Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync($ImagePath)) ([Windows.Storage.StorageFile])
            $stream = Await ($file.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream])
            $decoder = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
            $softwareBitmap = Await ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])

            $engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages()
            if ($null -eq $engine) {
                Write-Output "UNAVAILABLE:no_ocr_engine_for_user_profile_languages"
                exit 0
            }

            $result = Await ($engine.RecognizeAsync($softwareBitmap)) ([Windows.Media.Ocr.OcrResult])

            $linesOut = foreach ($line in $result.Lines) {
                $minX = [double]::MaxValue; $minY = [double]::MaxValue
                $maxX = [double]::MinValue; $maxY = [double]::MinValue
                foreach ($word in $line.Words) {
                    $r = $word.BoundingRect
                    if ($r.X -lt $minX) { $minX = $r.X }
                    if ($r.Y -lt $minY) { $minY = $r.Y }
                    if (($r.X + $r.Width) -gt $maxX) { $maxX = $r.X + $r.Width }
                    if (($r.Y + $r.Height) -gt $maxY) { $maxY = $r.Y + $r.Height }
                }
                [PSCustomObject]@{ Text = $line.Text; X = [int]$minX; Y = [int]$minY; Width = [int]($maxX - $minX); Height = [int]($maxY - $minY) }
            }

            $payload = [PSCustomObject]@{ FullText = $result.Text; Lines = @($linesOut) }
            Write-Output "RESULT:$($payload | ConvertTo-Json -Compress -Depth 5)"
            exit 0
        }
        catch {
            Write-Output "ERROR:$($_.Exception.Message)"
            exit 1
        }
        """;

    private sealed record OcrLineDto(
        [property: JsonPropertyName("Text")] string Text,
        [property: JsonPropertyName("X")] int X,
        [property: JsonPropertyName("Y")] int Y,
        [property: JsonPropertyName("Width")] int Width,
        [property: JsonPropertyName("Height")] int Height);

    private sealed record OcrPayloadDto(
        [property: JsonPropertyName("FullText")] string? FullText,
        [property: JsonPropertyName("Lines")] List<OcrLineDto>? Lines);

    public static (bool Success, string? FullText, IReadOnlyList<(string Text, int X, int Y, int Width, int Height)>? Lines, string? Error) RecognizeText(string imagePath, TimeSpan timeout)
    {
        var scriptPath = Path.Combine(Path.GetTempPath(), $"auren-ocr-{Guid.NewGuid():N}.ps1");
        try
        {
            File.WriteAllText(scriptPath, Script);

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{scriptPath}\" -ImagePath \"{EscapeArg(imagePath)}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };

            using var process = Process.Start(psi);
            if (process is null)
                return (false, null, null, "powershell_did_not_start");

            // Lecture asynchrone démarrée avant WaitForExit, pas après — sinon
            // un payload JSON assez gros (arbre d'accessibilité ou texte OCR
            // d'une capture plein écran) remplit le tampon du pipe stdout ;
            // PowerShell bloque alors en écrivant, ne sort jamais, et
            // WaitForExit attend la totalité du timeout pour rien (bug réel
            // observé sur une vraie machine avec l'OCR d'une capture plein écran).
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit((int)timeout.TotalMilliseconds))
            {
                try { process.Kill(entireProcessTree: true); } catch { /* already gone */ }
                return (false, null, null, "timed_out");
            }

            var output = stdoutTask.GetAwaiter().GetResult().Trim();
            return ParseOutput(output);
        }
        catch (Exception ex)
        {
            return (false, null, null, $"ocr_error: {ex.Message}");
        }
        finally
        {
            try { File.Delete(scriptPath); } catch { /* best effort */ }
        }
    }

    private static (bool Success, string? FullText, IReadOnlyList<(string Text, int X, int Y, int Width, int Height)>? Lines, string? Error) ParseOutput(string output)
    {
        if (output.StartsWith("RESULT:", StringComparison.Ordinal))
        {
            var raw = output["RESULT:".Length..];
            try
            {
                var payload = JsonSerializer.Deserialize<OcrPayloadDto>(raw);
                if (payload is null)
                    return (false, null, null, "empty_ocr_payload");

                var lines = (payload.Lines ?? []).Select(l => (l.Text, l.X, l.Y, l.Width, l.Height)).ToList();
                return (true, payload.FullText ?? string.Empty, lines, null);
            }
            catch (JsonException ex)
            {
                return (false, null, null, $"malformed_ocr_payload: {ex.Message}");
            }
        }

        if (output.StartsWith("UNAVAILABLE:", StringComparison.Ordinal))
            return (false, null, null, $"unavailable: {output["UNAVAILABLE:".Length..].Trim()}");

        if (output.StartsWith("ERROR:", StringComparison.Ordinal))
            return (false, null, null, output["ERROR:".Length..].Trim());

        return (false, null, null, string.IsNullOrEmpty(output) ? "no_output" : $"unexpected_output: {output}");
    }

    private static string EscapeArg(string value) => value.Replace("\"", "`\"");
}
