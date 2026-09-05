using Auren.Contracts;

namespace Auren.Core;

/// <summary>
/// Tiny persisted-state helper for capability 021, "Crash recovery et
/// reprise après coupure brutale". Deliberately left on AtomicFile rather
/// than migrated to SQLite (capability 016, now available) — this state
/// is a single small record with no query needs, so a whole-file rewrite
/// costs nothing measurable here. Grants and the kill switch moved to
/// SQLite because they're actually queried/indexed; this one just isn't,
/// and migrating it would be motion without benefit.
/// </summary>
public sealed class StateStore
{
    public sealed record SupervisorState(DateTimeOffset LastSavedUtc, string[] KnownRoles);

    private readonly string _path;

    public StateStore(string path)
    {
        _path = path;
    }

    public void Save(SupervisorState state) => AtomicFile.SaveJson(_path, state);

    public SupervisorState? Load() => AtomicFile.LoadJson<SupervisorState>(_path);
}
