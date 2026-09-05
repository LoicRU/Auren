using Auren.Contracts;
using Auren.Contracts.Sqlite;

namespace Auren.Memory;

/// <summary>
/// The combined, ordered migration list for whatever database file the
/// two memory stores share (today: "memory.db"). Same reason this
/// pattern exists for Core's policy.db (see CoreMigrations): each store
/// exposing its own migration statically and one caller combining them
/// is what actually prevents the self-migration ordering bug found and
/// fixed earlier in this project — not hoping constructors run in a
/// particular order.
/// </summary>
public static class MemoryMigrations
{
    public static readonly Migration[] All =
    [
        ShortTermMemoryStore.MemoriesTableMigration,
        EpisodicMemoryStore.EpisodicTableMigration,
        MemoryLifecycle.FlagsTableMigration,
        MemoryConflictResolver.ConflictsTableMigration,
    ];

    public static int ApplyAll(SqliteDatabase db, StructuredLogger logger) =>
        new SqliteMigrator(db, logger).Migrate(All);
}
