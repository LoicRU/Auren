using Auren.Contracts;

namespace Auren.Memory;

/// <summary>
/// Capability 072, "Préférences utilisateur" — deliberately NOT a new
/// encrypted store. A preference is exactly the shape capability 070
/// already solved: one current value, a full history of how it changed,
/// never silently overwritten. Each (user, key) pair gets its own tiny
/// scope ("preferences:{userId}:{key}"); EpisodicMemoryStore.Query
/// already returns only the current (non-superseded) memory for a scope,
/// so "the current value of this preference" falls out of the existing
/// mechanism for free — no new table, no new encryption, no new policy
/// resource pattern to reason about.
///
/// Confidence encodes how the preference was learned: 1.0 for something
/// the user explicitly stated, lower for something inferred from
/// behavior — carried straight through from capability 069/070's
/// provenance/confidence model rather than invented fresh here.
/// </summary>
public sealed class UserPreferenceStore(EpisodicMemoryStore episodic)
{
    private const double ExplicitConfidence = 1.0;
    private const double InferredConfidence = 0.6;

    private static string ScopeFor(string userId, string key) => $"preferences:{userId}:{key}";

    /// <summary>
    /// Sets a preference. If the key has no current value yet, this is a
    /// plain Record. If it does, and the new value actually differs, this
    /// goes through EpisodicMemoryStore.Correct — creating a new version
    /// and preserving the old one in history, exactly like correcting any
    /// other episodic memory. Re-setting an unchanged value is a no-op
    /// (returns the existing memory) rather than spawning a spurious
    /// history entry for "the user confirmed what was already true".
    /// </summary>
    public MemoryWriteResult SetPreference(
        ProcessRole caller, string userId, string key, string value, bool explicitlyConfirmed, string correlationId)
    {
        var scope = ScopeFor(userId, key);
        var provenance = explicitlyConfirmed ? "user:explicit" : "inferred";
        var confidence = explicitlyConfirmed ? ExplicitConfidence : InferredConfidence;

        var current = GetCurrentItem(caller, userId, key, correlationId);

        if (current is null)
            return episodic.Record(caller, scope, value, provenance, confidence, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);

        if (current.Content == value)
            return new MemoryWriteResult(true, current.MemoryId, null);

        return episodic.Correct(caller, current.MemoryId, value, provenance, confidence, correlationId);
    }

    public string? GetPreference(ProcessRole caller, string userId, string key, string correlationId) =>
        GetCurrentItem(caller, userId, key, correlationId)?.Content;

    /// <summary>Full change history for one preference, oldest first —
    /// "how did we get to the current value", never hidden.</summary>
    public IReadOnlyList<EpisodicMemoryItem> GetHistory(ProcessRole caller, string userId, string key, string correlationId)
    {
        var current = GetCurrentItem(caller, userId, key, correlationId);
        return current is null ? [] : episodic.GetHistory(caller, current.MemoryId, correlationId);
    }

    private EpisodicMemoryItem? GetCurrentItem(ProcessRole caller, string userId, string key, string correlationId)
    {
        var results = episodic.Query(caller, new MemoryQuery { Scope = ScopeFor(userId, key), TopK = 1 }, correlationId);
        return results.Count > 0 ? results[0].Item : null;
    }
}
