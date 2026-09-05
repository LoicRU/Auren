using Auren.Contracts;
using Auren.Contracts.Sqlite;

namespace Auren.Files;

/// <summary>Same combined-migration pattern as CoreMigrations and
/// MemoryMigrations — a single ordered list, applied once by the caller,
/// rather than each component self-migrating and risking the exact
/// ordering bug already found and fixed twice in this project.</summary>
public static class FileMigrations
{
    public static readonly Migration[] All =
    [
        FileGateway.FileTablesMigration,
    ];

    public static int ApplyAll(SqliteDatabase db, StructuredLogger logger) =>
        new SqliteMigrator(db, logger).Migrate(All);
}
