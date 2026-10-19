namespace Auren.Audio;

/// <summary>
/// Capacités 034-051 (voix/audio), décision du 2026-10-16
/// (docs/setup-manual.md) : whisper.cpp (STT) + Piper (TTS),
/// compilés/téléchargés localement, jamais via le réseau à l'exécution
/// — donc hors du filtre EmergencyFreeze zero-cloud, comme documenté.
///
/// Binaires et modèles vivent sous <c>vendor/</c> à la racine du dépôt
/// (gros, spécifiques à l'OS, jamais committés — voir .gitignore), donc
/// jamais livrés avec le code : chaque chemin est d'abord lu depuis une
/// variable d'environnement (même "guide me" pattern que
/// ANTHROPIC_API_KEY), et seulement à défaut résolu par défaut relatif
/// au dossier de sortie de CE process — même technique que
/// Auren.Core/Program.cs: ChildExe() pour résoudre les projets frères.
/// Un chemin résolu qui ne pointe vers aucun fichier réel n'est jamais
/// une exception : les deux moteurs rapportent "*_not_configured"
/// honnêtement, exactement comme AnthropicCloudProvider sans clé API.
/// </summary>
public static class VendorPaths
{
    public static string WhisperBin => Resolve("AUREN_WHISPER_BIN", Path.Combine("whisper.cpp", "build", "bin", "whisper-cli"));
    public static string WhisperModel => Resolve("AUREN_WHISPER_MODEL", Path.Combine("whisper.cpp", "models", "ggml-base.bin"));
    public static string PiperBin => Resolve("AUREN_PIPER_BIN", Path.Combine("piper", "piper"));
    public static string PiperVoice => Resolve("AUREN_PIPER_VOICE", Path.Combine("piper-voices", "fr_FR-siwis-medium", "fr_FR-siwis-medium.onnx"));

    private static string Resolve(string envVar, string defaultRelativeToVendor)
    {
        var fromEnv = Environment.GetEnvironmentVariable(envVar);
        if (!string.IsNullOrWhiteSpace(fromEnv)) return fromEnv;

        return Path.Combine(RepoRootGuess(), "vendor", defaultRelativeToVendor);
    }

    /// <summary>Walks up from this process's own output directory
    /// (src/Auren.Audio/bin/Debug/net8.0/) to the repo root — a guess,
    /// not a guarantee, which is exactly why every caller here treats a
    /// missing file at the resolved path as "not configured", never as
    /// a bug to crash on.</summary>
    private static string RepoRootGuess() =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
}
