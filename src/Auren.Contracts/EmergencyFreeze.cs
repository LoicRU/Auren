using Auren.Contracts.Sqlite;

namespace Auren.Contracts;

/// <summary>The three domains the capability's own title names. Kept as a
/// small closed set — this is deliberately not a general-purpose tagging
/// system, just the specific channels the manual calls out.</summary>
public enum FreezeCategory
{
    Network,
    Remote,
    Agents
}

public sealed record FreezeStatus
{
    public required FreezeCategory Category { get; init; }
    public required bool Frozen { get; init; }
    public DateTimeOffset? FrozenAtUtc { get; init; }
    public ProcessRole? FrozenBy { get; init; }
    public string? Reason { get; init; }
}

/// <summary>
/// Capability 015, "Emergency Freeze réseau / agents / remote". The
/// distinction from KillSwitch (014) is the whole point of this being a
/// separate capability: the kill switch is total — everything stops.
/// Emergency Freeze is scoped — you can freeze just remote access while
/// local Tools/Audio/SessionAgent work keeps running, which matters a lot
/// in practice (e.g. "cut off the network-facing stuff right now" without
/// interrupting a local task that has nothing to do with the network).
///
/// This codebase has no real network/remote/pairing layer yet — nothing
/// currently produces a PolicyRequest with Category set to Remote or
/// Network. This class and the Evaluate()-time check are still real,
/// tested infrastructure: the moment a future capability (remote control,
/// cloud sync, an agent framework) tags its requests with a category,
/// freezing that category works immediately, with no changes needed here.
/// </summary>
public sealed class EmergencyFreeze
{
    private readonly SqliteDatabase _db;
    private readonly StructuredLogger _logger;
    private readonly object _lock = new();

    public static readonly Migration FreezeTableMigration = new(3, "create emergency_freeze table",
        Apply: d =>
        {
            d.ExecuteNonQuery("""
                CREATE TABLE emergency_freeze (
                    category TEXT PRIMARY KEY,
                    frozen INTEGER NOT NULL,
                    frozen_at_utc TEXT NULL,
                    frozen_by TEXT NULL,
                    reason TEXT NULL
                );
                """);
            // One row per category, seeded unfrozen — same pattern as
            // KillSwitch's single always-present row, just one per category
            // instead of a single global row.
            foreach (var category in Enum.GetValues<FreezeCategory>())
            {
                d.ExecuteNonQuery(
                    "INSERT INTO emergency_freeze (category, frozen, frozen_at_utc, frozen_by, reason) VALUES (?1, 0, NULL, NULL, NULL)",
                    category.ToString());
            }
        },
        Down: d => d.ExecuteNonQuery("DROP TABLE emergency_freeze;"));

    public EmergencyFreeze(SqliteDatabase db, StructuredLogger logger)
    {
        _db = db;
        _logger = logger;
        // Migration applied by the caller — see CoreMigrations.All, and
        // PolicyEngine's constructor comment for why self-migration per
        // component was a real bug the first time this pattern was tried.
    }

    public bool IsFrozen(FreezeCategory category)
    {
        lock (_lock)
            return _db.ExecuteScalar<long>("SELECT frozen FROM emergency_freeze WHERE category = ?1", category.ToString()) == 1L;
    }

    public FreezeStatus GetStatus(FreezeCategory category)
    {
        lock (_lock)
        {
            var row = _db.Query(
                "SELECT frozen, frozen_at_utc, frozen_by, reason FROM emergency_freeze WHERE category = ?1",
                category.ToString()).Single();

            return new FreezeStatus
            {
                Category = category,
                Frozen = (long)row["frozen"]! == 1L,
                FrozenAtUtc = row["frozen_at_utc"] is string ts ? DateTimeOffset.Parse(ts) : null,
                FrozenBy = row["frozen_by"] is string role ? Enum.Parse<ProcessRole>(role) : null,
                Reason = row["reason"] as string
            };
        }
    }

    public IReadOnlyList<FreezeCategory> FrozenCategories()
    {
        lock (_lock)
        {
            return _db.Query("SELECT category FROM emergency_freeze WHERE frozen = 1")
                .Select(row => Enum.Parse<FreezeCategory>((string)row["category"]!))
                .ToList();
        }
    }

    public void Freeze(FreezeCategory category, ProcessRole triggeredBy, string reason, string? correlationId = null)
    {
        lock (_lock)
        {
            _db.ExecuteNonQuery(
                "UPDATE emergency_freeze SET frozen = 1, frozen_at_utc = ?1, frozen_by = ?2, reason = ?3 WHERE category = ?4",
                DateTimeOffset.UtcNow, triggeredBy.ToString(), reason, category.ToString());
        }

        _logger.Warn($"EMERGENCY FREEZE engaged on {category} by {triggeredBy}: {reason}", correlationId);
    }

    public void Unfreeze(FreezeCategory category, ProcessRole triggeredBy, string? correlationId = null)
    {
        lock (_lock)
        {
            _db.ExecuteNonQuery(
                "UPDATE emergency_freeze SET frozen = 0, frozen_at_utc = NULL, frozen_by = NULL, reason = NULL WHERE category = ?1",
                category.ToString());
        }

        _logger.Info($"Emergency freeze on {category} lifted by {triggeredBy}.", correlationId);
    }
}
