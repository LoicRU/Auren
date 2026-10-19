using Auren.Audio;

// Same no-framework harness as every other *.Tests project in this repo.
// Real binaries, real files — whisper.cpp/Piper under vendor/ (see
// docs/setup-manual.md), not mocked. If vendor/ isn't present on
// this machine, the *_not_configured tests still pass (that's the
// honest-degradation contract being tested) but the nominal/round-trip
// tests will fail loudly — that's a real "voice isn't set up here", not
// a silent skip, consistent with how this repo treats every other
// optional external dependency.

var results = new List<(string Name, bool Passed, string Detail)>();

{
    var (passed, detail) = await TestTtsNominalProducesRealWav();
    results.Add(("TTS nominal: Piper synthesizes real French text to a valid, non-empty WAV file", passed, detail));
}
{
    var (passed, detail) = await TestTtsRefusesEmptyText();
    results.Add(("TTS refusal: empty text is refused before any process is started", passed, detail));
}
{
    var (passed, detail) = await TestTtsHonestlyNotConfigured();
    results.Add(("TTS degradation: a missing binary/voice path is reported as tts_not_configured, never an exception", passed, detail));
}
{
    var (passed, detail) = await TestSttRoundTripTranscribesRealAudio();
    results.Add(("STT round trip: a WAV genuinely synthesized by Piper is genuinely transcribed back by whisper.cpp", passed, detail));
}
{
    var (passed, detail) = await TestSttRefusesMissingAudioFile();
    results.Add(("STT refusal: a non-existent audio path is refused as audio_file_not_found, never an exception", passed, detail));
}
{
    var (passed, detail) = await TestSttHonestlyNotConfigured();
    results.Add(("STT degradation: a missing binary/model path is reported as stt_not_configured, never an exception", passed, detail));
}

Console.WriteLine();
Console.WriteLine("=== Test summary ===");
var allPassed = true;
foreach (var (name, passed, detail) in results)
{
    Console.WriteLine($"[{(passed ? "PASS" : "FAIL")}] {name}{(detail.Length > 0 ? $" — {detail}" : "")}");
    allPassed &= passed;
}

return allPassed ? 0 : 1;

// ---- helpers ----

static string NewTempWavPath() => Path.Combine(Path.GetTempPath(), $"auren-audio-test-{Guid.NewGuid():N}.wav");

// ---- PiperTtsEngine tests ----

async Task<(bool, string)> TestTtsNominalProducesRealWav()
{
    var outputPath = NewTempWavPath();
    var result = await PiperTtsEngine.SynthesizeAsync(
        VendorPaths.PiperBin, VendorPaths.PiperVoice, "Bonjour, ceci est un test réel.", outputPath, TimeSpan.FromSeconds(30), CancellationToken.None);

    if (!result.Success) return (false, $"Success=false Error={result.Error}");

    var bytes = await File.ReadAllBytesAsync(outputPath);
    var isRealRiffWave = bytes.Length > 44 // real audio data, not just a bare header
        && bytes[0] == 'R' && bytes[1] == 'I' && bytes[2] == 'F' && bytes[3] == 'F'
        && bytes[8] == 'W' && bytes[9] == 'A' && bytes[10] == 'V' && bytes[11] == 'E';

    var ok = result.OutputWavPath == outputPath && isRealRiffWave;
    return (ok, ok ? "" : $"OutputWavPath={result.OutputWavPath} byteCount={bytes.Length} isRealRiffWave={isRealRiffWave}");
}

async Task<(bool, string)> TestTtsRefusesEmptyText()
{
    var outputPath = NewTempWavPath();
    var result = await PiperTtsEngine.SynthesizeAsync(
        VendorPaths.PiperBin, VendorPaths.PiperVoice, "   ", outputPath, TimeSpan.FromSeconds(30), CancellationToken.None);

    var ok = !result.Success && result.Error == "empty_text" && !File.Exists(outputPath);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error} fileExists={File.Exists(outputPath)}");
}

async Task<(bool, string)> TestTtsHonestlyNotConfigured()
{
    var outputPath = NewTempWavPath();
    var result = await PiperTtsEngine.SynthesizeAsync(
        "/nonexistent/piper", "/nonexistent/voice.onnx", "Bonjour", outputPath, TimeSpan.FromSeconds(5), CancellationToken.None);

    var ok = !result.Success && (result.Error?.StartsWith("tts_not_configured") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

// ---- WhisperSttEngine tests ----

async Task<(bool, string)> TestSttRoundTripTranscribesRealAudio()
{
    var audioPath = NewTempWavPath();
    var synthesized = await PiperTtsEngine.SynthesizeAsync(
        VendorPaths.PiperBin, VendorPaths.PiperVoice, "Bonjour, ceci est un test de transcription.", audioPath, TimeSpan.FromSeconds(30), CancellationToken.None);
    if (!synthesized.Success) return (false, $"setup failed: Piper synthesis did not succeed — {synthesized.Error}");

    var transcribed = await WhisperSttEngine.TranscribeAsync(
        VendorPaths.WhisperBin, VendorPaths.WhisperModel, audioPath, "fr", TimeSpan.FromSeconds(60), CancellationToken.None);

    // Real ASR output varies (a synthetic voice reading an unusual brand
    // name isn't always transcribed identically — see STATUS.md) so this
    // checks for a genuinely transcribed, non-trivial sentence containing
    // the one common word every real run has produced correctly, not an
    // exact string match.
    var ok = transcribed.Success && (transcribed.Text?.Contains("Bonjour", StringComparison.OrdinalIgnoreCase) ?? false);
    return (ok, ok ? "" : $"Success={transcribed.Success} Text='{transcribed.Text}' Error={transcribed.Error}");
}

async Task<(bool, string)> TestSttRefusesMissingAudioFile()
{
    var result = await WhisperSttEngine.TranscribeAsync(
        VendorPaths.WhisperBin, VendorPaths.WhisperModel, "/nonexistent/audio.wav", "fr", TimeSpan.FromSeconds(5), CancellationToken.None);

    var ok = !result.Success && result.Error == "audio_file_not_found";
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}

async Task<(bool, string)> TestSttHonestlyNotConfigured()
{
    var result = await WhisperSttEngine.TranscribeAsync(
        "/nonexistent/whisper-cli", "/nonexistent/model.bin", NewTempWavPath(), "fr", TimeSpan.FromSeconds(5), CancellationToken.None);

    var ok = !result.Success && (result.Error?.StartsWith("stt_not_configured") ?? false);
    return (ok, ok ? "" : $"Success={result.Success} Error={result.Error}");
}
