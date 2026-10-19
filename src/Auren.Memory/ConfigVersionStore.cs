using Auren.Contracts;

namespace Auren.Memory;

/// <summary>
/// Capability 248, "Config versioning" (manuel 140-326, hors de ce
/// dépôt — portée déduite du seul libellé, voir STATUS.md). Une valeur de
/// configuration a une valeur courante, un historique complet de ses
/// changements, et peut être restaurée à une version antérieure sur
/// demande explicite — exactement ce que 070/072 ont déjà résolu pour la
/// mémoire épisodique et les préférences utilisateur
/// (<see cref="UserPreferenceStore"/>). Même choix qu'alors : aucune
/// nouvelle table, aucun nouveau chiffrement, juste
/// <see cref="EpisodicMemoryStore.Correct"/> réutilisé avec un scope
/// "config:{key}".
///
/// Volontairement une classe séparée de <see cref="UserPreferenceStore"/>
/// plutôt que réutilisée telle quelle : une préférence peut être
/// explicite ou inférée (d'où sa confiance variable) ; une config est
/// toujours posée par un acteur explicite, donc confiance fixe à 1.0 ici.
/// Et <see cref="RollbackTo"/> — "revenir à ce que c'était il y a N
/// versions" — n'existe pas pour les préférences et est le cœur de ce que
/// "versioning" ajoute par rapport à 072.
/// </summary>
public sealed class ConfigVersionStore(EpisodicMemoryStore episodic)
{
    private const double Confidence = 1.0;
    private const string Provenance = "config:set";

    private static string ScopeFor(string configKey) => $"config:{configKey}";

    public MemoryWriteResult Set(ProcessRole caller, string configKey, string value, string correlationId)
    {
        var current = GetCurrentItem(caller, configKey, correlationId);

        if (current is null)
            return episodic.Record(caller, ScopeFor(configKey), value, Provenance, Confidence, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);

        if (current.Content == value)
            return new MemoryWriteResult(true, current.MemoryId, null);

        return episodic.Correct(caller, current.MemoryId, value, Provenance, Confidence, correlationId);
    }

    public string? GetCurrent(ProcessRole caller, string configKey, string correlationId) =>
        GetCurrentItem(caller, configKey, correlationId)?.Content;

    /// <summary>Full version history, oldest first — never hidden, even the
    /// versions a rollback has since superseded again.</summary>
    public IReadOnlyList<EpisodicMemoryItem> GetHistory(ProcessRole caller, string configKey, string correlationId)
    {
        var current = GetCurrentItem(caller, configKey, correlationId);
        return current is null ? [] : episodic.GetHistory(caller, current.MemoryId, correlationId);
    }

    /// <summary>
    /// Restores a prior version's content as the new current value. This is
    /// itself recorded as one more version — rolling back never deletes or
    /// rewrites the version being rolled back from, it just adds a new
    /// entry whose content happens to match an older one, so the full
    /// "how did we get here, including the rollback itself" trail survives.
    /// Refuses with "version_not_found" if versionMemoryId isn't actually
    /// part of this key's own history (never applies an unrelated memory's
    /// content just because the caller guessed an id).
    /// </summary>
    public MemoryWriteResult RollbackTo(ProcessRole caller, string configKey, string versionMemoryId, string correlationId)
    {
        var history = GetHistory(caller, configKey, correlationId);
        var target = history.FirstOrDefault(h => h.MemoryId == versionMemoryId);
        return target is null
            ? new MemoryWriteResult(false, null, "version_not_found")
            : Set(caller, configKey, target.Content, correlationId);
    }

    private EpisodicMemoryItem? GetCurrentItem(ProcessRole caller, string configKey, string correlationId)
    {
        var results = episodic.Query(caller, new MemoryQuery { Scope = ScopeFor(configKey), TopK = 1 }, correlationId);
        return results.Count > 0 ? results[0].Item : null;
    }
}
