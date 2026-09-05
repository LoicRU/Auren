using Auren.Contracts;
using Auren.Contracts.Security;
using Auren.Files;

namespace Auren.DevTools;

public sealed record GitCommandResult(bool Success, string? Output, string? Error, bool SecretsDetected);

/// <summary>
/// Capability 112, "Git status / diff / branches / commits" — read-only,
/// deliberately. Only status/diff/log/branch are allowlisted; nothing
/// that mutates repository state (commit, push, reset, checkout) is
/// reachable here — the manual is explicit that push/deploy needs its
/// own policy and target verification this codebase doesn't have yet.
/// Output is scanned for secrets (capability 117) before it's returned
/// or logged — a git diff is exactly the kind of content that can
/// accidentally contain a credential someone almost committed.
/// </summary>
public sealed class GitInspector(FileScopePolicy scopePolicy, PolicyEngine policy, AuditLog auditLog, StructuredLogger logger)
{
    private static readonly HashSet<string> AllowedSubcommands = new(StringComparer.Ordinal) { "status", "diff", "log", "branch" };

    public async Task<GitCommandResult> RunAsync(
        ProcessRole caller, string repoPath, string subcommand, string[] args, CancellationToken ct, string correlationId, TimeSpan? timeout = null)
    {
        if (!AllowedSubcommands.Contains(subcommand))
        {
            logger.Warn($"Git command denied: 'git {subcommand}' is not allowlisted (only status/diff/log/branch).", correlationId);
            auditLog.AppendActionReceipt(correlationId, caller, $"repo:{repoPath}", "git_run", false, "not_allowlisted");
            return new GitCommandResult(false, null, "not_allowlisted", false);
        }

        var scopeCheck = scopePolicy.Check(repoPath);
        if (!scopeCheck.Allowed)
        {
            logger.Warn($"Git command denied by scope policy: '{repoPath}' ({scopeCheck.Reason}).", correlationId);
            auditLog.AppendActionReceipt(correlationId, caller, $"repo:{scopeCheck.CanonicalPath}", "git_run", false, scopeCheck.Reason);
            return new GitCommandResult(false, null, $"scope_denied: {scopeCheck.Reason}", false);
        }

        var resource = $"repo:{scopeCheck.CanonicalPath}";
        var decision = policy.Evaluate(new PolicyRequest { Subject = caller, Resource = resource, Action = $"git_{subcommand}", Risk = RiskLevel.Low }, correlationId);
        auditLog.AppendPolicyDecision(correlationId, caller, resource, $"git_{subcommand}", decision.Allowed, decision.Reason);
        if (!decision.Allowed)
        {
            auditLog.AppendActionReceipt(correlationId, caller, resource, "git_run", false, "policy_denied");
            return new GitCommandResult(false, null, $"policy_denied: {decision.Reason}", false);
        }

        var (exitCode, output, timedOut) = await ProcessRunner.RunAsync(
            "git", $"{subcommand} {string.Join(" ", args)}", scopeCheck.CanonicalPath, timeout ?? TimeSpan.FromSeconds(30), ct);

        var secretScan = SecretDetector.Scan(output);
        // A diff can legitimately contain something that looks like a
        // credential someone almost committed — surfacing THAT it
        // happened matters, but the raw text never leaves this method.
        var safeOutput = secretScan.ContainsSecrets ? "[output withheld: possible secret detected in git output]" : output;

        logger.Info(
            $"git {subcommand} in '{scopeCheck.CanonicalPath}': exitCode={exitCode} timedOut={timedOut} secretsDetected={secretScan.ContainsSecrets}.",
            correlationId);
        auditLog.AppendActionReceipt(correlationId, caller, resource, "git_run", exitCode == 0 && !timedOut, $"exitCode={exitCode}");

        var success = exitCode == 0 && !timedOut && !secretScan.ContainsSecrets;
        var error = timedOut ? "timed_out" : secretScan.ContainsSecrets ? "secrets_detected" : (exitCode != 0 ? $"exit_code_{exitCode}" : null);
        return new GitCommandResult(success, safeOutput, error, secretScan.ContainsSecrets);
    }
}
