using System.Text.Json;
using Auren.Audio;
using Auren.Contracts;

if (args.Length < 1)
{
    Console.Error.WriteLine("Usage: Auren.Audio <pipeName>");
    return 1;
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

await ChildRuntime.RunAsync(
    ProcessRole.Audio,
    args[0],
    onCommand: async command => command.Action switch
    {
        "ping" => new CommandResultPayload { Success = true, ResultJson = "\"pong\"" },
        "crash" => throw new InvalidOperationException("simulated crash for testing"),
        "transcribe" => await HandleTranscribeAsync(command.ArgsJson, cts.Token),
        "synthesize" => await HandleSynthesizeAsync(command.ArgsJson, cts.Token),
        _ => new CommandResultPayload { Success = false, Error = $"Unknown action '{command.Action}'." }
    },
    cts.Token);

return 0;

// Capacités 034-051 (voix/audio) : whisper.cpp (STT) et Piper (TTS),
// deux process locaux réels shellés depuis ici — ce child process reste
// la frontière IPC typée que son propre commentaire de placeholder
// promettait déjà, le vrai travail (WhisperSttEngine/PiperTtsEngine) vit
// dans sa propre classe testable indépendamment de l'IPC.

static async Task<CommandResultPayload> HandleTranscribeAsync(string? argsJson, CancellationToken ct)
{
    TranscribeArgs parsed;
    try { parsed = ParseArgs<TranscribeArgs>(argsJson); }
    catch (JsonException ex) { return new CommandResultPayload { Success = false, Error = $"invalid_arguments: {ex.Message}" }; }

    if (string.IsNullOrWhiteSpace(parsed.AudioPath))
        return new CommandResultPayload { Success = false, Error = "invalid_arguments: audioPath is required" };

    var result = await WhisperSttEngine.TranscribeAsync(
        VendorPaths.WhisperBin, VendorPaths.WhisperModel, parsed.AudioPath,
        parsed.Language ?? "fr", TimeSpan.FromSeconds(60), ct);

    return result.Success
        ? new CommandResultPayload { Success = true, ResultJson = JsonSerializer.Serialize(new { text = result.Text }) }
        : new CommandResultPayload { Success = false, Error = result.Error };
}

static async Task<CommandResultPayload> HandleSynthesizeAsync(string? argsJson, CancellationToken ct)
{
    SynthesizeArgs parsed;
    try { parsed = ParseArgs<SynthesizeArgs>(argsJson); }
    catch (JsonException ex) { return new CommandResultPayload { Success = false, Error = $"invalid_arguments: {ex.Message}" }; }

    if (string.IsNullOrWhiteSpace(parsed.Text))
        return new CommandResultPayload { Success = false, Error = "invalid_arguments: text is required" };
    if (string.IsNullOrWhiteSpace(parsed.OutputPath))
        return new CommandResultPayload { Success = false, Error = "invalid_arguments: outputPath is required" };

    var result = await PiperTtsEngine.SynthesizeAsync(
        VendorPaths.PiperBin, VendorPaths.PiperVoice, parsed.Text, parsed.OutputPath, TimeSpan.FromSeconds(30), ct);

    return result.Success
        ? new CommandResultPayload { Success = true, ResultJson = JsonSerializer.Serialize(new { outputPath = result.OutputWavPath }) }
        : new CommandResultPayload { Success = false, Error = result.Error };
}

static T ParseArgs<T>(string? argsJson) where T : new()
{
    if (string.IsNullOrWhiteSpace(argsJson)) return new T();
    return JsonSerializer.Deserialize<T>(argsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new T();
}

sealed record TranscribeArgs
{
    public string? AudioPath { get; init; }
    public string? Language { get; init; }
}

sealed record SynthesizeArgs
{
    public string? Text { get; init; }
    public string? OutputPath { get; init; }
}
