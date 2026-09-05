using System.Text.RegularExpressions;

namespace Auren.Contracts.Security;

/// <summary>Which label matched and roughly where — deliberately never
/// the matched text itself. A scanner that logs what it found would
/// defeat its own purpose.</summary>
public sealed record SecretMatch(string Label, int Position);

public sealed record SecretScanResult(bool ContainsSecrets, IReadOnlyList<SecretMatch> Matches);

/// <summary>
/// Capability 117, "Secret detector et sécurité repository" — pattern
/// heuristics for common secret formats, honestly scoped: this catches
/// well-known shapes (cloud provider key prefixes, PEM private key
/// headers, bearer-token-shaped strings, generic "password ="
/// assignments) and nothing it hasn't been told to look for. It is not a
/// claim of perfect or semantic secret detection — a novel or
/// creatively-obfuscated secret can still slip through. What it is: a
/// fast, deterministic, pre-LLM check the manual calls for ("faire les
/// contrôles rapides déterministes avant tout appel IA coûteux"), meant
/// to run before content reaches a cloud model, a commit, or a log line
/// — reused here by GitInspector and DevCommandRunner for exactly that.
///
/// Never captures or returns the matched text itself, only the label and
/// position — a scanner whose output could itself leak the secret it
/// found would defeat its own purpose.
/// </summary>
public static class SecretDetector
{
    private static readonly (string Label, Regex Pattern)[] Patterns =
    [
        ("aws_access_key", new Regex(@"\bAKIA[0-9A-Z]{16}\b", RegexOptions.Compiled)),
        ("private_key_header", new Regex(@"-----BEGIN (RSA |EC |OPENSSH |DSA )?PRIVATE KEY-----", RegexOptions.Compiled)),
        ("github_token", new Regex(@"\bgh[pousr]_[A-Za-z0-9]{36,}\b", RegexOptions.Compiled)),
        ("slack_token", new Regex(@"\bxox[baprs]-[A-Za-z0-9-]{10,}\b", RegexOptions.Compiled)),
        ("generic_api_key_assignment", new Regex(@"(?i)(api[_-]?key|secret|token)\s*[:=]\s*['""]?[A-Za-z0-9_\-\/+=]{16,}['""]?", RegexOptions.Compiled)),
        ("generic_password_assignment", new Regex(@"(?i)\bpassword\s*[:=]\s*['""]?[^\s'""]{6,}['""]?", RegexOptions.Compiled)),
        ("jwt_like", new Regex(@"\beyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\b", RegexOptions.Compiled)),
        ("connection_string_credential", new Regex(@"(?i)(Password|Pwd)=[^;'""\s]{4,}", RegexOptions.Compiled)),
    ];

    public static SecretScanResult Scan(string content)
    {
        var matches = new List<SecretMatch>();
        foreach (var (label, pattern) in Patterns)
        {
            foreach (Match m in pattern.Matches(content))
                matches.Add(new SecretMatch(label, m.Index));
        }
        return new SecretScanResult(matches.Count > 0, matches);
    }
}
