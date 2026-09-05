using Auren.Contracts.Sqlite;

namespace Auren.Contracts;

public sealed record KillSwitchStatus
{
    public required bool Engaged { get; init; }
    public DateTimeOffset? EngagedAtUtc { get; init; }
    public ProcessRole? EngagedBy { get; init; }
    public string? Reason { get; init; }
}

/// <summary>
/// Capability 014, "Kill Switch général". The single, deterministic,
/// always-checked-first override: while engaged, PolicyEngine.Evaluate
/// denies every request regardless of any grant that would otherwise
/// allow it — this is "refuser par défaut, permettre explicitement"
/// taken to its logical conclusion at the top of the whole system.
///
/// Persisted in the same SQLite database as the grants table (capability
/// 016), sharing its migration sequence, because the two are the same
/// trust boundary: whatever protects grants from being silently rewritten
/// should protect the kill switch's own state the same way. Fail-safe by
/// construction — engaging it, then crashing or restarting, must leave
/// the system still locked down, never silently reopened.
/// </summary>
public sealed class KillSwitch
{
    private readonly SqliteDatabase _db;
    private readonly StructuredLogger _logger;
    private readonly object _lock = new();

    /// <summary>Fired synchronously from Engage(), after the state is
    /// durably persisted. Core wires this to actually stop running work —
    /// kept as an event rather than a hard dependency so Contracts never
    /// needs to know about ProcessSupervisor.</summary>
    public event Action<ProcessRole, string>? Engaged;
    public event Action<ProcessRole>? Resumed;

    /// <summary>Exposed statically for the same reason as
    /// PolicyEngine.GrantsTableMigration — see <see cref="CoreMigrations.All"/>.</summary>
    public static readonly Migration KillSwitchTableMigration = new(2, "create kill_switch table",
        Apply: d =>
        {
            d.ExecuteNonQuery("""
                CREATE TABLE kill_switch (
                    id INTEGER PRIMARY KEY CHECK (id = 1),
                    engaged INTEGER NOT NULL,
                    engaged_at_utc TEXT NULL,
                    engaged_by TEXT NULL,
                    engaged_reason TEXT NULL
                );
                """);
            d.ExecuteNonQuery(
                "INSERT INTO kill_switch (id, engaged, engaged_at_utc, engaged_by, engaged_reason) VALUES (1, 0, NULL, NULL, NULL);");
        },
        Down: d => d.ExecuteNonQuery("DROP TABLE kill_switch;"));

    public KillSwitch(SqliteDatabase db, StructuredLogger logger)
    {
        _db = db;
        _logger = logger;
        // Migration applied by the caller — see PolicyEngine's constructor
        // comment for why self-migration per component was a real bug here.
    }

    /// <summary>Checked by PolicyEngine before every single decision — the
    /// one call every code path in the system ultimately depends on.</summary>
    public bool IsEngaged
    {
        get
        {
            lock (_lock)
                return _db.ExecuteScalar<long>("SELECT engaged FROM kill_switch WHERE id = 1") == 1L;
        }
    }

    public KillSwitchStatus GetStatus()
    {
        lock (_lock)
        {
            var row = _db.Query("SELECT engaged, engaged_at_utc, engaged_by, engaged_reason FROM kill_switch WHERE id = 1").Single();
            var engaged = (long)row["engaged"]! == 1L;
            return new KillSwitchStatus
            {
                Engaged = engaged,
                EngagedAtUtc = row["engaged_at_utc"] is string ts ? DateTimeOffset.Parse(ts) : null,
                EngagedBy = row["engaged_by"] is string role ? Enum.Parse<ProcessRole>(role) : null,
                Reason = row["engaged_reason"] as string
            };
        }
    }

    public void Engage(ProcessRole triggeredBy, string reason, string? correlationId = null)
    {
        lock (_lock)
        {
            _db.ExecuteNonQuery(
                "UPDATE kill_switch SET engaged = 1, engaged_at_utc = ?1, engaged_by = ?2, engaged_reason = ?3 WHERE id = 1",
                DateTimeOffset.UtcNow, triggeredBy.ToString(), reason);
        }

        // Error level, not Info/Warn: engaging the kill switch is always a
        // significant event worth standing out in operational logs.
        _logger.Error($"KILL SWITCH ENGAGED by {triggeredBy}: {reason}", correlationId);
        Engaged?.Invoke(triggeredBy, reason);
    }

    public void Resume(ProcessRole triggeredBy, string? correlationId = null)
    {
        lock (_lock)
        {
            _db.ExecuteNonQuery(
                "UPDATE kill_switch SET engaged = 0, engaged_at_utc = NULL, engaged_by = NULL, engaged_reason = NULL WHERE id = 1");
        }

        _logger.Info($"Kill switch resumed by {triggeredBy}. Normal operation restored.", correlationId);
        Resumed?.Invoke(triggeredBy);
    }
}
