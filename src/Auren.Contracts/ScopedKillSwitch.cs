using Auren.Contracts.Sqlite;

namespace Auren.Contracts;

public sealed record ScopedKillSwitchStatus
{
    public required string ScopeKey { get; init; }
    public required DateTimeOffset EngagedAtUtc { get; init; }
    public required ProcessRole EngagedBy { get; init; }
    public required string Reason { get; init; }
}

/// <summary>
/// Capacités 301/302, "kill switch plugin/modèle" (manuel 140-326, hors
/// de ce dépôt — portée déduite du seul libellé, voir STATUS.md). Le
/// Kill Switch global (014) arrête tout, sans exception — exactement ce
/// qu'il faut en urgence générale, mais trop large pour désactiver UN
/// modèle ou UN plugin précis sans couper le reste du système qui
/// tourne bien. <see cref="EmergencyFreeze"/> (015) est déjà scopé, mais
/// par catégorie large (Network/Remote/Agents), pas par identité
/// individuelle d'un modèle ou d'un plugin.
///
/// Ce que cette classe ajoute : des interrupteurs nommés par clé de scope
/// libre — "model:local-ollama", "plugin:some-plugin-name" — persistés
/// et vérifiés par <see cref="PolicyEngine.Evaluate"/> pour toute
/// ressource qui correspond exactement à une clé engagée (ou qui en est
/// un sous-chemin, "plugin:x:detail" sous "plugin:x"), avant même de
/// chercher un grant. Optionnel et sans effet par défaut
/// (<see cref="PolicyEngine"/> ne le vérifie que si on lui en fournit
/// un) — zéro changement de comportement pour tout appelant existant qui
/// n'en construit pas un.
/// </summary>
public sealed class ScopedKillSwitch
{
    public static readonly Migration ScopedKillSwitchTableMigration = new(4, "create scoped_kill_switch table",
        Apply: d =>
        {
            d.ExecuteNonQuery("""
                CREATE TABLE scoped_kill_switch (
                    scope_key TEXT PRIMARY KEY,
                    engaged_at_utc TEXT NOT NULL,
                    engaged_by TEXT NOT NULL,
                    reason TEXT NOT NULL
                );
                """);
        },
        Down: d => d.ExecuteNonQuery("DROP TABLE scoped_kill_switch;"));

    private readonly SqliteDatabase _db;
    private readonly StructuredLogger _logger;
    private readonly object _lock = new();

    public ScopedKillSwitch(SqliteDatabase db, StructuredLogger logger)
    {
        _db = db;
        _logger = logger;
    }

    public void Engage(string scopeKey, ProcessRole triggeredBy, string reason, string? correlationId = null)
    {
        lock (_lock)
        {
            _db.ExecuteNonQuery(
                """
                INSERT INTO scoped_kill_switch (scope_key, engaged_at_utc, engaged_by, reason)
                VALUES (?1, ?2, ?3, ?4)
                ON CONFLICT(scope_key) DO UPDATE SET engaged_at_utc = ?2, engaged_by = ?3, reason = ?4
                """,
                scopeKey, DateTimeOffset.UtcNow, triggeredBy.ToString(), reason);
        }
        _logger.Warn($"Scoped kill switch '{scopeKey}' engaged by {triggeredBy}: {reason}.", correlationId);
    }

    public void Resume(string scopeKey, string? correlationId = null)
    {
        lock (_lock)
        {
            _db.ExecuteNonQuery("DELETE FROM scoped_kill_switch WHERE scope_key = ?1", scopeKey);
        }
        _logger.Info($"Scoped kill switch '{scopeKey}' resumed.", correlationId);
    }

    public bool IsEngaged(string scopeKey)
    {
        lock (_lock)
        {
            return _db.ExecuteScalar<long>("SELECT COUNT(*) FROM scoped_kill_switch WHERE scope_key = ?1", scopeKey) > 0;
        }
    }

    /// <summary>The engaged scope key that covers <paramref name="resource"/>
    /// — an exact match, or an engaged key that is an ancestor of it
    /// ("plugin:x" covers "plugin:x:detail", never "plugin:x-other" —
    /// the same colon-boundary convention PolicyEngine's own pattern
    /// matching uses, so a prefix never accidentally swallows a sibling
    /// resource). Null if nothing currently engaged blocks it.</summary>
    public string? FindBlockingScope(string resource)
    {
        lock (_lock)
        {
            foreach (var key in ListEngagedKeysUnlocked())
                if (resource == key || resource.StartsWith(key + ":", StringComparison.Ordinal))
                    return key;
            return null;
        }
    }

    public IReadOnlyList<ScopedKillSwitchStatus> ListEngaged()
    {
        lock (_lock)
        {
            return _db.Query("SELECT scope_key, engaged_at_utc, engaged_by, reason FROM scoped_kill_switch ORDER BY scope_key")
                .Select(row => new ScopedKillSwitchStatus
                {
                    ScopeKey = (string)row["scope_key"]!,
                    EngagedAtUtc = DateTimeOffset.Parse((string)row["engaged_at_utc"]!),
                    EngagedBy = Enum.Parse<ProcessRole>((string)row["engaged_by"]!),
                    Reason = (string)row["reason"]!
                })
                .ToList();
        }
    }

    private IEnumerable<string> ListEngagedKeysUnlocked() =>
        _db.Query("SELECT scope_key FROM scoped_kill_switch").Select(row => (string)row["scope_key"]!);
}
