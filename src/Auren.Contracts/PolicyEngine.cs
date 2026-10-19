using System.Text.Json;
using Auren.Contracts.Sqlite;

namespace Auren.Contracts;

/// <summary>
/// Capabilities 008 (Policy Engine central), 009 (Niveaux de risque et
/// matrice de permissions), and 010 (Permissions temporaires / session /
/// permanentes) — now backed by SQLite (capability 016) instead of a
/// whole-file JSON rewrite on every grant/revoke/consumption. Owns its
/// own dedicated database file for now: since it's the first component
/// migrated to SQLite, there's no shared schema-version numbering to
/// coordinate with yet. A future consolidation onto one shared AUREN
/// database, once more components migrate, just means passing in an
/// already-open SqliteDatabase and letting this engine's migration take
/// the next free version number in a combined list.
///
/// Deliberately never touches an LLM: a model may propose an action, but
/// approval is always this deterministic grant lookup, per the manual's
/// explicit requirement ("le modèle peut proposer mais ne peut jamais
/// s'auto-autoriser").
/// </summary>
public sealed class PolicyEngine
{
    /// <summary>Exposed statically so a caller can combine it with other
    /// components' migrations into one ordered list applied once — see
    /// <see cref="CoreMigrations.All"/>.</summary>
    public static readonly Migration GrantsTableMigration = new(1, "create grants table",
        Apply: d =>
        {
            d.ExecuteNonQuery("""
                CREATE TABLE grants (
                    grant_id TEXT PRIMARY KEY,
                    subject TEXT NOT NULL,
                    resource_pattern TEXT NOT NULL,
                    allowed_actions TEXT NOT NULL,
                    max_risk INTEGER NOT NULL,
                    grant_type TEXT NOT NULL,
                    granted_at_utc TEXT NOT NULL,
                    expires_at_utc TEXT NULL,
                    max_uses INTEGER NULL,
                    use_count INTEGER NOT NULL,
                    revoked INTEGER NOT NULL,
                    granted_by TEXT NOT NULL
                );
                """);
            d.ExecuteNonQuery("CREATE INDEX idx_grants_subject ON grants(subject);");
        },
        Down: d => d.ExecuteNonQuery("DROP TABLE grants;"));

    private readonly SqliteDatabase _db;
    private readonly StructuredLogger _logger;
    private readonly KillSwitch _killSwitch;
    private readonly EmergencyFreeze _emergencyFreeze;
    private readonly ScopedKillSwitch? _scopedKillSwitch;
    private PluginRegistry? _pluginRegistry;
    private readonly object _lock = new();

    /// <summary>Capability 227: attached after construction rather than
    /// taken as a constructor parameter, because PluginRegistry itself
    /// needs a PolicyEngine to gate its own register/enable/disable
    /// actions — a constructor parameter would make the two classes
    /// construct each other. Same "optional, no behavior change if never
    /// called" guarantee as the ScopedKillSwitch parameter below.</summary>
    public void AttachPluginRegistry(PluginRegistry pluginRegistry) => _pluginRegistry = pluginRegistry;

    /// <summary><paramref name="scopedKillSwitch"/> (capacités 301/302) is
    /// optional and defaults to none, so every existing caller that
    /// doesn't pass one gets the exact same behavior as before — adding
    /// this tier never changes what an existing test or integration point
    /// already relied on.</summary>
    public PolicyEngine(SqliteDatabase db, StructuredLogger logger, KillSwitch killSwitch, EmergencyFreeze emergencyFreeze, ScopedKillSwitch? scopedKillSwitch = null)
    {
        _db = db;
        _logger = logger;
        _killSwitch = killSwitch;
        _emergencyFreeze = emergencyFreeze;
        _scopedKillSwitch = scopedKillSwitch;
        // Migration is applied by the caller (see CoreMigrations.All) —
        // this constructor no longer runs it directly. Two components
        // (this one and KillSwitch) share one database file, and each
        // self-migrating independently created a real bug: whichever
        // constructed first would apply only its own migration and skip
        // the other's, since SqliteMigrator only knows the list it's
        // given. A single combined, ordered list applied once is the
        // actual fix — not construction-order discipline, which is too
        // easy to silently break again later.
    }

    public string GrantPermanent(ProcessRole subject, string resourcePattern, IEnumerable<string> actions, RiskLevel maxRisk, string grantedBy) =>
        AddGrant(subject, resourcePattern, actions, maxRisk, GrantType.Permanent, expiresAtUtc: null, maxUses: null, grantedBy);

    public string GrantSession(ProcessRole subject, string resourcePattern, IEnumerable<string> actions, RiskLevel maxRisk, TimeSpan duration, string grantedBy) =>
        AddGrant(subject, resourcePattern, actions, maxRisk, GrantType.Session, DateTimeOffset.UtcNow + duration, maxUses: null, grantedBy);

    /// <summary>maxUses = 1 is the common case: a one-shot elevated
    /// approval that can never be replayed, satisfying the manual's
    /// anti-replay requirement without needing a separate mechanism.</summary>
    public string GrantTemporary(ProcessRole subject, string resourcePattern, IEnumerable<string> actions, RiskLevel maxRisk, TimeSpan validFor, int? maxUses, string grantedBy) =>
        AddGrant(subject, resourcePattern, actions, maxRisk, GrantType.Temporary, DateTimeOffset.UtcNow + validFor, maxUses, grantedBy);

    private string AddGrant(ProcessRole subject, string resourcePattern, IEnumerable<string> actions, RiskLevel maxRisk, GrantType type, DateTimeOffset? expiresAtUtc, int? maxUses, string grantedBy)
    {
        lock (_lock)
        {
            var grantId = Guid.NewGuid().ToString("N");
            var actionsArray = actions.ToArray();
            var actionsJson = JsonSerializer.Serialize(actionsArray);
            long? maxUsesArg = maxUses.HasValue ? maxUses.Value : null;

            _db.ExecuteNonQuery(
                """
                INSERT INTO grants
                    (grant_id, subject, resource_pattern, allowed_actions, max_risk, grant_type, granted_at_utc, expires_at_utc, max_uses, use_count, revoked, granted_by)
                VALUES
                    (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9, 0, 0, ?10)
                """,
                grantId, subject.ToString(), resourcePattern, actionsJson, (long)maxRisk, type.ToString(),
                DateTimeOffset.UtcNow, expiresAtUtc, maxUsesArg, grantedBy);

            _logger.Info($"Grant {grantId} created: {subject} may {string.Join(",", actionsArray)} on '{resourcePattern}' (type={type}, maxRisk={maxRisk}).");
            return grantId;
        }
    }

    /// <summary>Immediate revocation — capability 010's "révocation
    /// immédiate". Takes effect on the very next Evaluate call; there is
    /// no cache to invalidate because Evaluate always reads live state.</summary>
    public bool Revoke(string grantId, string? correlationId = null)
    {
        lock (_lock)
        {
            _db.ExecuteNonQuery("UPDATE grants SET revoked = 1 WHERE grant_id = ?1 AND revoked = 0", grantId);
            var changed = _db.Changes() > 0;
            if (changed) _logger.Info($"Grant {grantId} revoked.", correlationId);
            return changed;
        }
    }

    /// <summary>Non-sensitive counts for capability 029's diagnostic
    /// bundle — grant metadata (subject, resource pattern, risk ceiling)
    /// is policy configuration, not a secret, so surfacing counts here is
    /// safe. Never includes anything from outside the grants table.</summary>
    public PolicySnapshot GetSnapshot()
    {
        lock (_lock)
        {
            var now = DateTimeOffset.UtcNow;
            var total = _db.ExecuteScalar<long>("SELECT COUNT(*) FROM grants");
            var revoked = _db.ExecuteScalar<long>("SELECT COUNT(*) FROM grants WHERE revoked = 1");
            var expired = _db.ExecuteScalar<long>(
                "SELECT COUNT(*) FROM grants WHERE revoked = 0 AND expires_at_utc IS NOT NULL AND expires_at_utc <= ?1", now);
            var active = total - revoked - expired;
            return new PolicySnapshot((int)total, (int)active, (int)revoked, (int)expired);
        }
    }

    /// <summary>
    /// The one deterministic decision point. Deny-by-default: absence of
    /// a matching, active, non-exhausted grant is itself the denial — not
    /// a special case of it. Filters as much as possible in SQL (subject,
    /// revoked, expiry), then finishes resource-pattern/action/risk
    /// matching in C#, exactly as before the SQLite migration — only the
    /// storage changed, not the decision logic itself.
    /// </summary>
    public PolicyDecision Evaluate(PolicyRequest request, string? correlationId = null)
    {
        lock (_lock)
        {
            // Capability 014: checked before anything else, unconditionally.
            // No grant, however permanent or broad, can override this — the
            // kill switch is the one decision that isn't a lookup against
            // the grants table at all.
            if (_killSwitch.IsEngaged)
            {
                _logger.Warn(
                    $"Policy denied: {request.Subject} action='{request.Action}' on '{request.Resource}' — kill switch is engaged.",
                    correlationId);
                return PolicyDecision.Deny("kill_switch_engaged");
            }

            // Capability 015: scoped freeze, checked next — after the
            // total kill switch, before any grant lookup. Only requests
            // that opted into a category are affected; everything else
            // (the vast majority of requests today) is untouched.
            if (request.Category is { } category && _emergencyFreeze.IsFrozen(category))
            {
                _logger.Warn(
                    $"Policy denied: {request.Subject} action='{request.Action}' on '{request.Resource}' — {category} is under emergency freeze.",
                    correlationId);
                return PolicyDecision.Deny($"category_frozen:{category}");
            }

            // Capacités 301/302: a scoped kill switch, checked next — after
            // the category freeze, still before any grant lookup, and
            // still unconditional for the resources it covers (same "no
            // grant overrides this" principle as the global kill switch,
            // just narrowed to a specific model/plugin/etc. instead of
            // everything). Nothing changes for any request outside what's
            // currently engaged, and nothing changes at all when no
            // ScopedKillSwitch was ever supplied.
            if (_scopedKillSwitch?.FindBlockingScope(request.Resource) is { } blockingScope)
            {
                _logger.Warn(
                    $"Policy denied: {request.Subject} action='{request.Action}' on '{request.Resource}' — scoped kill switch '{blockingScope}' is engaged.",
                    correlationId);
                return PolicyDecision.Deny($"scoped_kill_switch_engaged:{blockingScope}");
            }

            // Capability 227: a plugin resource ("plugin:{id}") is only
            // ever invocable if it's actually registered and enabled —
            // checked here so this is a property of the policy engine
            // itself, not something every future plugin-invoking caller
            // has to remember to check separately. The registry's own
            // management resource ("plugin_registry") never matches this
            // prefix, so managing the registry is unaffected.
            if (_pluginRegistry is not null && request.Resource.StartsWith("plugin:", StringComparison.Ordinal)
                && !_pluginRegistry.IsRegisteredAndEnabled(request.Resource["plugin:".Length..]))
            {
                _logger.Warn(
                    $"Policy denied: {request.Subject} action='{request.Action}' on '{request.Resource}' — plugin not registered or disabled.",
                    correlationId);
                return PolicyDecision.Deny("plugin_not_registered_or_disabled");
            }

            var now = DateTimeOffset.UtcNow;
            var candidates = _db.Query(
                """
                SELECT grant_id, resource_pattern, allowed_actions, max_risk, grant_type, max_uses, use_count
                FROM grants
                WHERE subject = ?1 AND revoked = 0 AND (expires_at_utc IS NULL OR expires_at_utc > ?2)
                """,
                request.Subject.ToString(), now);

            foreach (var row in candidates)
            {
                var resourcePattern = (string)row["resource_pattern"]!;
                if (!Matches(resourcePattern, request.Resource)) continue;

                var actions = JsonSerializer.Deserialize<string[]>((string)row["allowed_actions"]!) ?? [];
                if (!actions.Contains("*") && !actions.Contains(request.Action)) continue;

                var maxRisk = (RiskLevel)(long)row["max_risk"]!;
                if (request.Risk > maxRisk) continue;

                var maxUses = row["max_uses"] as long?;
                var useCount = (long)row["use_count"]!;
                if (maxUses is not null && useCount >= maxUses) continue;

                var grantId = (string)row["grant_id"]!;

                if (maxUses is not null)
                    _db.ExecuteNonQuery("UPDATE grants SET use_count = use_count + 1 WHERE grant_id = ?1", grantId);

                _logger.Info(
                    $"Policy allowed: {request.Subject} action='{request.Action}' on '{request.Resource}' via grant {grantId} (type={(string)row["grant_type"]!}).",
                    correlationId);
                return PolicyDecision.Allow();
            }

            _logger.Warn(
                $"Policy denied: {request.Subject} action='{request.Action}' on '{request.Resource}' risk={request.Risk} — no active matching grant.",
                correlationId);
            return PolicyDecision.Deny("no_matching_grant");
        }
    }

    private static bool Matches(string pattern, string resource) =>
        pattern.EndsWith("*", StringComparison.Ordinal)
            ? resource.StartsWith(pattern[..^1], StringComparison.Ordinal)
            : pattern == resource;
}
