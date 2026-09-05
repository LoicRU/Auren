using Auren.Contracts;
using Auren.Files;

namespace Auren.DevTools;

public sealed record DetectedStack(string Name, string Marker);

public sealed record RepoInfo
{
    public required string RootPath { get; init; }
    public required IReadOnlyList<DetectedStack> DetectedStacks { get; init; }
    public required bool IsGitRepo { get; init; }
    public required int FileCount { get; init; }
}

/// <summary>
/// Capability 111, "Assistant développement : détection stack / repo".
/// Answers "what kind of project is this and how big" from real
/// filesystem markers — no guessing, no LLM call needed for something a
/// handful of Directory.EnumerateFiles checks answers deterministically.
/// Goes through the same FileScopePolicy (102) as every other file
/// operation: a repo outside AUREN's allowed scope is never inspected,
/// same as it would never be read or written.
/// </summary>
public sealed class RepoInspector(FileScopePolicy scopePolicy, PolicyEngine policy, AuditLog auditLog, StructuredLogger logger, int maxFilesToCount = 50_000)
{
    private static readonly (string Stack, string[] Markers)[] StackMarkers =
    [
        (".NET", ["*.csproj", "*.sln", "*.fsproj"]),
        ("Node.js", ["package.json"]),
        ("Python", ["requirements.txt", "pyproject.toml", "setup.py"]),
        ("Rust", ["Cargo.toml"]),
        ("Go", ["go.mod"]),
        ("Java (Maven)", ["pom.xml"]),
        ("Java/Kotlin (Gradle)", ["build.gradle", "build.gradle.kts"]),
    ];

    public RepoInfo? Inspect(ProcessRole caller, string repoPath, string correlationId)
    {
        var scopeCheck = scopePolicy.Check(repoPath);
        if (!scopeCheck.Allowed)
        {
            logger.Warn($"Repo inspection denied by scope policy: '{repoPath}' ({scopeCheck.Reason}).", correlationId);
            auditLog.AppendActionReceipt(correlationId, caller, $"repo:{scopeCheck.CanonicalPath}", "inspect", false, scopeCheck.Reason);
            return null;
        }

        var resource = $"repo:{scopeCheck.CanonicalPath}";
        var decision = policy.Evaluate(new PolicyRequest { Subject = caller, Resource = resource, Action = "inspect", Risk = RiskLevel.Low }, correlationId);
        auditLog.AppendPolicyDecision(correlationId, caller, resource, "inspect", decision.Allowed, decision.Reason);
        if (!decision.Allowed)
        {
            auditLog.AppendActionReceipt(correlationId, caller, resource, "inspect", false, "policy_denied");
            return null;
        }

        var root = scopeCheck.CanonicalPath;
        if (!Directory.Exists(root))
        {
            auditLog.AppendActionReceipt(correlationId, caller, resource, "inspect", false, "not_found");
            return null;
        }

        var detected = new List<DetectedStack>();
        foreach (var (stack, markers) in StackMarkers)
        {
            foreach (var marker in markers)
            {
                if (Directory.EnumerateFiles(root, marker, SearchOption.TopDirectoryOnly).Any())
                {
                    detected.Add(new DetectedStack(stack, marker));
                    break;
                }
            }
        }

        var isGitRepo = Directory.Exists(Path.Combine(root, ".git"));
        var fileCount = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Take(maxFilesToCount).Count();

        logger.Info($"Repo inspected: '{root}' -> {detected.Count} stack(s) detected, isGitRepo={isGitRepo}, fileCount={fileCount}.", correlationId);
        auditLog.AppendActionReceipt(correlationId, caller, resource, "inspect", true, $"stacks={detected.Count},files={fileCount}");

        return new RepoInfo { RootPath = root, DetectedStacks = detected, IsGitRepo = isGitRepo, FileCount = fileCount };
    }
}
