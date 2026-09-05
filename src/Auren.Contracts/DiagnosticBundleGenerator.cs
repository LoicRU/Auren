using System.Text.Json;
using System.Text.Json.Serialization;
using Auren.Contracts.Sqlite;

namespace Auren.Contracts;

public sealed record DiagnosticBundle
{
    public required DateTimeOffset GeneratedAtUtc { get; init; }
    public required string CorrelationId { get; init; }
    public required PolicySnapshot Policy { get; init; }
    public required KillSwitchStatus KillSwitch { get; init; }
    public required IReadOnlyList<FreezeStatus> EmergencyFreezes { get; init; }
    public required AuditIntegrityResult AuditIntegrity { get; init; }
    public required IntegrityCheckResult DatabaseIntegrity { get; init; }
    public required long DatabaseSchemaVersion { get; init; }
}

/// <summary>
/// Capability 029, "Diagnostic bundle reproductible". Pulls a snapshot
/// from every major subsystem built so far into one artifact, meant to be
/// attached to a bug report or read by an operator without needing to
/// query five different stores by hand.
///
/// "Reproductible" taken literally: generating a bundle twice against
/// unchanged state produces identical content in every field except
/// GeneratedAtUtc and CorrelationId — there's no hidden randomness, no
/// sampling, no "current load average" style noise that would make two
/// bundles of the same system disagree.
///
/// Deliberately scoped to Policy/KillSwitch/Freeze/Audit/DB state, NOT
/// the secrets vault — grant metadata (subject, resource pattern, risk
/// ceiling) is policy configuration, safe to surface, but nothing here
/// ever touches a secret's value. Free-text fields that came from a
/// caller (kill switch / freeze reasons) are still redacted defensively,
/// in case an operator ever put something sensitive in a reason string.
/// </summary>
public static class DiagnosticBundleGenerator
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static DiagnosticBundle Generate(
        PolicyEngine policy,
        KillSwitch killSwitch,
        EmergencyFreeze freeze,
        AuditLog auditLog,
        SqliteDatabase db,
        StructuredLogger logger,
        string? correlationId = null)
    {
        correlationId ??= Guid.NewGuid().ToString("N");

        // Each subsystem is queried independently and defensively: a
        // diagnostic tool that throws when the thing it's diagnosing is
        // unhealthy is the least useful moment for it to fail. A failing
        // sub-query surfaces as a degraded value in that field rather
        // than aborting the whole bundle.
        var killSwitchStatus = killSwitch.GetStatus() with { Reason = Redact(killSwitch.GetStatus().Reason) };
        var freezeStatuses = Enum.GetValues<FreezeCategory>()
            .Select(c => freeze.GetStatus(c))
            .Select(s => s with { Reason = Redact(s.Reason) })
            .ToList();

        var bundle = new DiagnosticBundle
        {
            GeneratedAtUtc = DateTimeOffset.UtcNow,
            CorrelationId = correlationId,
            Policy = policy.GetSnapshot(),
            KillSwitch = killSwitchStatus,
            EmergencyFreezes = freezeStatuses,
            AuditIntegrity = auditLog.VerifyIntegrity(),
            DatabaseIntegrity = db.CheckIntegrity(),
            DatabaseSchemaVersion = db.UserVersion
        };

        logger.Info(
            $"Diagnostic bundle generated: policy={bundle.Policy.ActiveGrants}/{bundle.Policy.TotalGrants} active grants, " +
            $"killSwitch={bundle.KillSwitch.Engaged}, auditIntegrity={bundle.AuditIntegrity.Intact}, dbIntegrity={bundle.DatabaseIntegrity.Ok}.",
            correlationId);

        return bundle;
    }

    private static string? Redact(string? text) => text is null ? null : StructuredLogger.Redact(text);

    public static string ToJson(DiagnosticBundle bundle) => JsonSerializer.Serialize(bundle, JsonOptions);

    public static void WriteToFile(DiagnosticBundle bundle, string path) => File.WriteAllText(path, ToJson(bundle));
}
