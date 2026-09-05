using Auren.Contracts;
using Auren.Contracts.Security;
using Auren.Files;

namespace Auren.DevTools;

public sealed record DevCommandResult(bool Success, int ExitCode, string? Output, bool TimedOut, bool SecretsDetected, string? Error);

/// <summary>
/// Capability 113, "Run / build / test / lint / typecheck" — arbitrary
/// shell execution is exactly what the manual's "sandbox pour code non
/// fiable et commandes avec allowlist quand possible" warns against.
/// Only a fixed (command, first-argument) allowlist is reachable: no
/// caller, however it's invoked, can run anything outside it. Every
/// invocation has a real timeout (default 5 minutes) and its output is
/// scanned for secrets before being returned — a build log or test
/// failure trace can leak an embedded credential as easily as a git diff
/// can.
/// </summary>
public sealed class DevCommandRunner(FileScopePolicy scopePolicy, PolicyEngine policy, AuditLog auditLog, StructuredLogger logger)
{
    private static readonly Dictionary<string, HashSet<string>> Allowlist = new(StringComparer.Ordinal)
    {
        ["dotnet"] = new(StringComparer.Ordinal) { "build", "test", "format" },
        ["npm"] = new(StringComparer.Ordinal) { "install", "ci", "run", "test", "build" },
        ["git"] = new(StringComparer.Ordinal) { "status", "diff", "log", "branch" },
    };

    public async Task<DevCommandResult> RunAsync(
        ProcessRole caller, string workDir, string command, string[] args, CancellationToken ct, string correlationId, TimeSpan? timeout = null)
    {
        if (!Allowlist.TryGetValue(command, out var allowedSubcommands) || args.Length == 0 || !allowedSubcommands.Contains(args[0]))
        {
            logger.Warn($"Command denied: '{command} {string.Join(" ", args)}' is not allowlisted.", correlationId);
            auditLog.AppendActionReceipt(correlationId, caller, $"command:{command}", "run", false, "not_allowlisted");
            return new DevCommandResult(false, -1, null, false, false, "not_allowlisted");
        }

        var scopeCheck = scopePolicy.Check(workDir);
        if (!scopeCheck.Allowed)
        {
            logger.Warn($"Command denied by scope policy: '{workDir}' ({scopeCheck.Reason}).", correlationId);
            auditLog.AppendActionReceipt(correlationId, caller, $"command:{command}", "run", false, scopeCheck.Reason);
            return new DevCommandResult(false, -1, null, false, false, $"scope_denied: {scopeCheck.Reason}");
        }

        var resource = $"command:{command}";
        var decision = policy.Evaluate(new PolicyRequest { Subject = caller, Resource = resource, Action = "run", Risk = RiskLevel.Medium }, correlationId);
        auditLog.AppendPolicyDecision(correlationId, caller, resource, "run", decision.Allowed, decision.Reason);
        if (!decision.Allowed)
        {
            auditLog.AppendActionReceipt(correlationId, caller, resource, "run", false, "policy_denied");
            return new DevCommandResult(false, -1, null, false, false, $"policy_denied: {decision.Reason}");
        }

        var effectiveTimeout = timeout ?? TimeSpan.FromMinutes(5);
        var (exitCode, output, timedOut) = await ProcessRunner.RunAsync(command, string.Join(" ", args), scopeCheck.CanonicalPath, effectiveTimeout, ct);

        var secretScan = SecretDetector.Scan(output);
        var safeOutput = secretScan.ContainsSecrets ? "[output withheld: possible secret detected in command output]" : output;

        logger.Info(
            $"Command '{command} {args[0]}' in '{scopeCheck.CanonicalPath}': exitCode={exitCode} timedOut={timedOut} secretsDetected={secretScan.ContainsSecrets}.",
            correlationId);
        auditLog.AppendActionReceipt(correlationId, caller, resource, "run", exitCode == 0 && !timedOut, $"exitCode={exitCode}");

        var success = exitCode == 0 && !timedOut && !secretScan.ContainsSecrets;
        var error = timedOut ? "timed_out" : secretScan.ContainsSecrets ? "secrets_detected" : (exitCode != 0 ? $"exit_code_{exitCode}" : null);
        return new DevCommandResult(success, exitCode, safeOutput, timedOut, secretScan.ContainsSecrets, error);
    }
}
