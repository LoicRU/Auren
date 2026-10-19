using Auren.Contracts.Sqlite;

namespace Auren.Contracts;

/// <summary>
/// The combined, ordered migration list for whatever database file a
/// component chooses to share with PolicyEngine/KillSwitch (today: Core's
/// "policy.db"). Applying this once, before constructing any of the
/// components below, is what makes their version numbers (1, 2, ...)
/// mean anything — each component exposing its own migration statically
/// and a single caller combining them is what actually prevents the
/// self-migration ordering bug this was built to fix, rather than just
/// hoping constructors run in the right order forever.
/// </summary>
public static class CoreMigrations
{
    public static readonly Migration[] All =
    [
        PolicyEngine.GrantsTableMigration,
        KillSwitch.KillSwitchTableMigration,
        EmergencyFreeze.FreezeTableMigration,
        ScopedKillSwitch.ScopedKillSwitchTableMigration,
        PluginRegistry.PluginRegistryTableMigration,
    ];

    public static int ApplyAll(SqliteDatabase db, StructuredLogger logger) =>
        new SqliteMigrator(db, logger).Migrate(All);
}
