using Auren.Contracts.Sqlite;

namespace Auren.Contracts;

public sealed record PluginDescriptor
{
    public required string PluginId { get; init; }
    public required string Name { get; init; }
    public required string Version { get; init; }
    public string? Description { get; init; }
}

public sealed record RegisteredPlugin
{
    public required PluginDescriptor Descriptor { get; init; }
    public required bool Enabled { get; init; }
    public required DateTimeOffset RegisteredAtUtc { get; init; }
}

/// <summary>
/// Capability 227, "plugin registry local" (manuel 140-326, hors de ce
/// dépôt — portée déduite du seul libellé, voir STATUS.md). Un registre,
/// pas un chargeur : ce projet n'a pas (et cette capacité n'ajoute pas)
/// de mécanisme de chargement dynamique d'assemblies — ce serait une
/// capacité bien plus large, distincte, et pas dans la liste proposée.
/// Ce que 227 ajoute concrètement : savoir quels plugins existent, sous
/// quel nom/version, et s'ils sont actuellement activés — la source de
/// vérité locale qu'un futur invocateur de plugin consulterait avant
/// d'agir, et surtout, le point d'application réel : un plugin jamais
/// enregistré ou explicitement désactivé ne peut **jamais** être invoqué,
/// vérifié directement dans <see cref="PolicyEngine.Evaluate"/> plutôt
/// que laissé à la discrétion de chaque appelant.
///
/// Distinct de <see cref="ScopedKillSwitch"/> (301/302) par intention :
/// "enabled=false" ici est un état déclaratif, administratif ("ce plugin
/// n'est pas installé/activé"), persistant jusqu'à réactivation
/// explicite ; un kill switch scopé est opérationnel, "coupé en urgence
/// suite à un incident". Les deux composent naturellement — un plugin
/// peut être enregistré et activé ici, mais encore coupé temporairement
/// par un kill switch scopé sur sa ressource, sans que les deux
/// mécanismes se marchent dessus.
/// </summary>
public sealed class PluginRegistry
{
    public static readonly Migration PluginRegistryTableMigration = new(5, "create plugin_registry table",
        Apply: d =>
        {
            d.ExecuteNonQuery("""
                CREATE TABLE plugin_registry (
                    plugin_id TEXT PRIMARY KEY,
                    name TEXT NOT NULL,
                    version TEXT NOT NULL,
                    description TEXT NULL,
                    enabled INTEGER NOT NULL,
                    registered_at_utc TEXT NOT NULL
                );
                """);
        },
        Down: d => d.ExecuteNonQuery("DROP TABLE plugin_registry;"));

    private const string Resource = "plugin_registry";

    private readonly SqliteDatabase _db;
    private readonly PolicyEngine _policy;
    private readonly AuditLog _auditLog;
    private readonly StructuredLogger _logger;
    private readonly object _lock = new();

    public PluginRegistry(SqliteDatabase db, PolicyEngine policy, AuditLog auditLog, StructuredLogger logger)
    {
        _db = db;
        _policy = policy;
        _auditLog = auditLog;
        _logger = logger;
    }

    public bool Register(ProcessRole caller, PluginDescriptor descriptor, string correlationId)
    {
        if (!Authorize(caller, "register", RiskLevel.Medium, correlationId)) return false;

        lock (_lock)
        {
            _db.ExecuteNonQuery(
                """
                INSERT INTO plugin_registry (plugin_id, name, version, description, enabled, registered_at_utc)
                VALUES (?1, ?2, ?3, ?4, 1, ?5)
                ON CONFLICT(plugin_id) DO UPDATE SET name = ?2, version = ?3, description = ?4
                """,
                descriptor.PluginId, descriptor.Name, descriptor.Version, descriptor.Description, DateTimeOffset.UtcNow);
        }

        _logger.Info($"Plugin '{descriptor.PluginId}' ({descriptor.Name} v{descriptor.Version}) registered by {caller}.", correlationId);
        _auditLog.AppendActionReceipt(correlationId, caller, $"plugin:{descriptor.PluginId}", "register", true, $"{descriptor.Name} v{descriptor.Version}");
        return true;
    }

    public bool Unregister(ProcessRole caller, string pluginId, string correlationId)
    {
        if (!Authorize(caller, "unregister", RiskLevel.Medium, correlationId)) return false;

        int changed;
        lock (_lock)
        {
            _db.ExecuteNonQuery("DELETE FROM plugin_registry WHERE plugin_id = ?1", pluginId);
            changed = _db.Changes();
        }

        _logger.Info($"Plugin '{pluginId}' unregistered by {caller} (existed={changed > 0}).", correlationId);
        _auditLog.AppendActionReceipt(correlationId, caller, $"plugin:{pluginId}", "unregister", changed > 0, null);
        return changed > 0;
    }

    public bool SetEnabled(ProcessRole caller, string pluginId, bool enabled, string correlationId)
    {
        if (!Authorize(caller, enabled ? "enable" : "disable", RiskLevel.Medium, correlationId)) return false;

        int changed;
        lock (_lock)
        {
            _db.ExecuteNonQuery("UPDATE plugin_registry SET enabled = ?1 WHERE plugin_id = ?2", enabled ? 1 : 0, pluginId);
            changed = _db.Changes();
        }

        _logger.Info($"Plugin '{pluginId}' {(enabled ? "enabled" : "disabled")} by {caller} (existed={changed > 0}).", correlationId);
        _auditLog.AppendActionReceipt(correlationId, caller, $"plugin:{pluginId}", enabled ? "enable" : "disable", changed > 0, null);
        return changed > 0;
    }

    public IReadOnlyList<RegisteredPlugin>? ListAll(ProcessRole caller, string correlationId)
    {
        if (!Authorize(caller, "list", RiskLevel.Low, correlationId)) return null;

        lock (_lock)
        {
            return _db.Query("SELECT plugin_id, name, version, description, enabled, registered_at_utc FROM plugin_registry ORDER BY plugin_id")
                .Select(ToRegisteredPlugin)
                .ToList();
        }
    }

    /// <summary>The cheap, ungated, internal check <see cref="PolicyEngine.Evaluate"/>
    /// calls directly — same convention as <c>KillSwitch.IsEngaged</c> and
    /// <c>ScopedKillSwitch.FindBlockingScope</c>: a local lookup, not
    /// itself an audited action (the request it's gating already is).</summary>
    public bool IsRegisteredAndEnabled(string pluginId)
    {
        lock (_lock)
        {
            return _db.ExecuteScalar<long>("SELECT COUNT(*) FROM plugin_registry WHERE plugin_id = ?1 AND enabled = 1", pluginId) > 0;
        }
    }

    private bool Authorize(ProcessRole caller, string action, RiskLevel risk, string correlationId)
    {
        var decision = _policy.Evaluate(new PolicyRequest { Subject = caller, Resource = Resource, Action = action, Risk = risk }, correlationId);
        _auditLog.AppendPolicyDecision(correlationId, caller, Resource, action, decision.Allowed, decision.Reason);
        if (!decision.Allowed)
            _auditLog.AppendActionReceipt(correlationId, caller, Resource, action, false, "policy_denied");
        return decision.Allowed;
    }

    private static RegisteredPlugin ToRegisteredPlugin(Dictionary<string, object?> row) => new()
    {
        Descriptor = new PluginDescriptor
        {
            PluginId = (string)row["plugin_id"]!,
            Name = (string)row["name"]!,
            Version = (string)row["version"]!,
            Description = row["description"] as string
        },
        Enabled = (long)row["enabled"]! == 1L,
        RegisteredAtUtc = DateTimeOffset.Parse((string)row["registered_at_utc"]!)
    };
}
