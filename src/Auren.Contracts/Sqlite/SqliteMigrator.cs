using Auren.Contracts;

namespace Auren.Contracts.Sqlite;

/// <summary>One migration: bump from Version-1 to Version by running Apply
/// inside a transaction the migrator manages. Down, when provided, reverts
/// exactly that transition — capability 017's "rollback de migration".
/// Optional because not every migration is safely revertible (e.g. one
/// that drops a column and can't get the data back) — RollbackTo refuses
/// to proceed past a migration missing one rather than silently skipping it.</summary>
public sealed record Migration(int Version, string Description, Action<SqliteDatabase> Apply, Action<SqliteDatabase>? Down = null);

/// <summary>
/// Capability 016's "schéma versionné" requirement, made literal:
/// SQLite's built-in <c>PRAGMA user_version</c> integer IS the schema
/// version — no separate schema_versions table needed, one less thing
/// that could itself get out of sync with reality.
///
/// Each migration runs inside its own transaction; user_version is bumped
/// as the last statement of that same transaction. A crash at any point
/// during a migration means the transaction never committed, so on next
/// startup user_version still reads the old value and the (unchanged)
/// migration is simply retried from scratch — this is what makes "crash
/// au milieu d'une migration" a non-event rather than a corruption case.
/// </summary>
public sealed class SqliteMigrator(SqliteDatabase db, StructuredLogger logger)
{
    public int Migrate(IReadOnlyList<Migration> migrations)
    {
        var ordered = migrations.OrderBy(m => m.Version).ToList();
        for (var i = 1; i < ordered.Count; i++)
        {
            if (ordered[i].Version == ordered[i - 1].Version)
                throw new InvalidOperationException($"Duplicate migration version {ordered[i].Version}.");
        }

        var current = db.UserVersion;
        logger.Info($"SqliteMigrator: current schema version={current}.");

        var applied = 0;
        foreach (var migration in ordered.Where(m => m.Version > current))
        {
            logger.Info($"SqliteMigrator: applying migration {migration.Version} — {migration.Description}");

            using var tx = db.BeginTransaction();
            try
            {
                migration.Apply(db);
                db.UserVersion = migration.Version;
                tx.Commit();
                applied++;
            }
            catch (Exception ex)
            {
                logger.Error($"SqliteMigrator: migration {migration.Version} failed and was rolled back: {ex.Message}");
                throw; // tx.Dispose() rolls back; user_version is untouched, so a retry on next startup redoes this migration cleanly
            }
        }

        logger.Info($"SqliteMigrator: {applied} migration(s) applied. Schema now at version {db.UserVersion}.");
        return applied;
    }

    /// <summary>
    /// Reverts migrations in descending order down to (and including)
    /// targetVersion+1, leaving the schema at exactly targetVersion. Each
    /// step is its own transaction, same crash-safety story as Migrate:
    /// a crash mid-rollback leaves user_version at whatever the last
    /// fully-committed step left it at, and calling RollbackTo again with
    /// the same target simply continues from there.
    ///
    /// Refuses outright — before touching anything — if any migration
    /// between the current version and the target has no Down action.
    /// Partial rollback (revert what you can, silently stop) would leave
    /// the schema in a state nothing declared as intentional.
    /// </summary>
    public void RollbackTo(IReadOnlyList<Migration> migrations, int targetVersion)
    {
        var current = db.UserVersion;
        if (targetVersion >= current)
        {
            logger.Info($"SqliteMigrator: rollback target {targetVersion} is not below current version {current}; nothing to do.");
            return;
        }

        var toRevert = migrations
            .Where(m => m.Version > targetVersion && m.Version <= current)
            .OrderByDescending(m => m.Version)
            .ToList();

        var missingDown = toRevert.FirstOrDefault(m => m.Down is null);
        if (missingDown is not null)
            throw new InvalidOperationException(
                $"Cannot roll back to version {targetVersion}: migration {missingDown.Version} ({missingDown.Description}) has no Down action.");

        foreach (var migration in toRevert)
        {
            logger.Info($"SqliteMigrator: rolling back migration {migration.Version} — {migration.Description}");

            using var tx = db.BeginTransaction();
            try
            {
                migration.Down!(db);
                db.UserVersion = migration.Version - 1;
                tx.Commit();
            }
            catch (Exception ex)
            {
                logger.Error($"SqliteMigrator: rollback of migration {migration.Version} failed and was rolled back: {ex.Message}");
                throw;
            }
        }

        logger.Info($"SqliteMigrator: rollback complete. Schema now at version {db.UserVersion}.");
    }
}
