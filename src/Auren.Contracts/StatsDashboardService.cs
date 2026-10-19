using Auren.Contracts.Context;

namespace Auren.Contracts;

public sealed record AuditActivitySummary
{
    public required int TotalEntries { get; init; }
    public required int PolicyDecisionCount { get; init; }
    public required int PolicyAllowedCount { get; init; }
    public required int PolicyDeniedCount { get; init; }
    public required int ActionReceiptCount { get; init; }
    public required int ActionSuccessCount { get; init; }
    public required int ActionFailureCount { get; init; }
    public required bool IntegrityIntact { get; init; }
}

public sealed record DashboardSnapshot
{
    public required DateTimeOffset GeneratedAtUtc { get; init; }
    public required TokenAnalyticsSummary ModelUsage { get; init; }
    public required AuditActivitySummary Audit { get; init; }
    public required KillSwitchStatus KillSwitch { get; init; }
    public required IReadOnlyList<FreezeStatus> Freezes { get; init; }
}

/// <summary>
/// Capacités 185-188, "stats/dashboards" (manuel 140-326, hors de ce
/// dépôt — portée déduite du seul libellé, voir STATUS.md) : un instantané
/// en lecture seule de l'état du système, assemblé à partir de
/// mécanismes déjà réels plutôt que de nouveaux compteurs inventés —
/// usage/coût modèle (<see cref="TokenAnalyticsCollector"/>, déjà câblé
/// dans <c>ModelRouter</c> depuis l'audit B-8), activité et intégrité du
/// journal d'audit (<see cref="AuditLog"/>, 011/012), et l'état courant
/// du Kill Switch (014) et des gels d'urgence (015). Rien de ceci n'est
/// stocké à nouveau : chaque champ est recalculé à la demande à partir de
/// la source déjà faisant autorité.
///
/// Le tableau de bord lui-même est gated par le Policy Engine comme
/// n'importe quelle autre capacité (ressource "dashboard:summary") —
/// même si ce qu'il expose n'est que des agrégats, un agrégat sur
/// l'usage ou l'activité du système reste une information qu'un rôle non
/// autorisé ne doit pas pouvoir lire silencieusement.
/// </summary>
public sealed class StatsDashboardService(
    TokenAnalyticsCollector tokenAnalytics, AuditLog auditLog, KillSwitch killSwitch, EmergencyFreeze emergencyFreeze, PolicyEngine policy)
{
    private const string Resource = "dashboard:summary";

    public DashboardSnapshot? GetSnapshot(ProcessRole caller, string correlationId)
    {
        var decision = policy.Evaluate(new PolicyRequest { Subject = caller, Resource = Resource, Action = "view", Risk = RiskLevel.Low }, correlationId);
        auditLog.AppendPolicyDecision(correlationId, caller, Resource, "view", decision.Allowed, decision.Reason);
        if (!decision.Allowed)
        {
            auditLog.AppendActionReceipt(correlationId, caller, Resource, "view", false, "policy_denied");
            return null;
        }

        var entries = auditLog.ReadAll();
        var policyEntries = entries.Where(e => e.Kind == AuditEntryKind.PolicyDecision).ToList();
        var receiptEntries = entries.Where(e => e.Kind == AuditEntryKind.ActionReceipt).ToList();

        var audit = new AuditActivitySummary
        {
            TotalEntries = entries.Count,
            PolicyDecisionCount = policyEntries.Count,
            PolicyAllowedCount = policyEntries.Count(e => e.PolicyAllowed == true),
            PolicyDeniedCount = policyEntries.Count(e => e.PolicyAllowed == false),
            ActionReceiptCount = receiptEntries.Count,
            ActionSuccessCount = receiptEntries.Count(e => e.ResultSuccess == true),
            ActionFailureCount = receiptEntries.Count(e => e.ResultSuccess == false),
            IntegrityIntact = auditLog.VerifyIntegrity().Intact
        };

        var snapshot = new DashboardSnapshot
        {
            GeneratedAtUtc = DateTimeOffset.UtcNow,
            ModelUsage = tokenAnalytics.GetSummary(),
            Audit = audit,
            KillSwitch = killSwitch.GetStatus(),
            Freezes = Enum.GetValues<FreezeCategory>().Select(emergencyFreeze.GetStatus).ToList()
        };

        auditLog.AppendActionReceipt(correlationId, caller, Resource, "view", true, $"auditEntries={audit.TotalEntries}");
        return snapshot;
    }
}
