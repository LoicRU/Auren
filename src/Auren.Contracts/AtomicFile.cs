using System.Text.Json;

namespace Auren.Contracts;

/// <summary>
/// Write-temp-then-rename JSON persistence, shared so this guarantee is
/// implemented exactly once rather than re-derived per capability. Every
/// capacité that persists local state (021 crash recovery, 006 secrets
/// vault, 007 key rotation...) needs the same property: a crash mid-write
/// must never leave a corrupt or half-written file behind.
/// </summary>
public static class AtomicFile
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static void SaveJson<T>(string path, T value)
    {
        var json = JsonSerializer.Serialize(value, Options);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, path, overwrite: true); // atomic for same-volume renames on both Windows and Linux
    }

    public static T? LoadJson<T>(string path)
    {
        if (!File.Exists(path)) return default;
        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<T>(json, Options);
        }
        catch (JsonException)
        {
            // Corrupt file: treat as absent rather than throwing. Callers
            // that need stricter handling (e.g. "this must never happen for
            // the secrets vault") wrap this and decide for themselves.
            return default;
        }
    }
}
