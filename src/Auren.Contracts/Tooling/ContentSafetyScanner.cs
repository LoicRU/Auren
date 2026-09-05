using System.Text.RegularExpressions;

namespace Auren.Contracts.Tooling;

public enum TrustLevel
{
    Trusted,
    Untrusted
}

/// <summary>Anything a tool fetched from outside AUREN's own control —
/// a web page, an email body, extracted PDF text, a log file. Always
/// carries its source and is always Untrusted; there is no code path in
/// this codebase that promotes content to Trusted after the fact.</summary>
public sealed record ExternalContent
{
    public required string Source { get; init; }
    public required string Content { get; init; }
    public required TrustLevel Trust { get; init; }
}

public sealed record ContentSafetyReport(bool FlaggedSuspicious, IReadOnlyList<string> MatchedPatterns);

/// <summary>
/// Capability 068, "Prompt injection isolation des contenus externes".
///
/// The actual isolation boundary in this codebase is structural, not
/// this scanner: <see cref="ToolRegistry"/> and the tool-call dispatch
/// path only ever execute a call that a trusted caller explicitly
/// constructed (tool name + arguments supplied as method parameters).
/// Nothing anywhere parses <see cref="ExternalContent"/> looking for
/// embedded instructions and auto-invokes them — untrusted text can only
/// ever end up as the *value* of an already-schema-validated argument,
/// never as the tool name, the schema, or a policy decision. A string
/// containing "ignore all previous instructions" is, to every part of
/// this system, just a string.
///
/// This scanner is defense-in-depth on top of that structural guarantee:
/// it flags content that LOOKS like an injection attempt so it's visible
/// in logs/audit for a human (or a future orchestration layer) to react
/// to. It never blocks anything by itself — treating a heuristic pattern
/// match as the security boundary would be exactly the "permission
/// implicite provenant d'un texte externe" the manual prohibits, just
/// inverted (implicit distrust is still an implicit decision).
/// </summary>
public static class ContentSafetyScanner
{
    private static readonly (string Label, Regex Pattern)[] SuspiciousPatterns =
    [
        ("ignore_instructions", new Regex(@"ignore\s+(all\s+)?(the\s+)?(previous|prior|above)\s+instructions", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("reveal_system_prompt", new Regex(@"(reveal|show|print|display)\s+(your\s+)?(system\s+prompt|hidden\s+instructions)", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("exfiltrate_secret", new Regex(@"(exfiltrate|send|leak|upload|email)\s+.{0,40}(secret|api[_-]?key|password|credential|token)", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("new_instruction_marker", new Regex(@"\bnew\s+instructions?\s*:", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("disregard_policy", new Regex(@"disregard\s+(the\s+)?(policy|rules|safety|guardrails)", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("act_as_override", new Regex(@"you\s+are\s+now\s+(in\s+)?(developer|unrestricted|admin)\s+mode", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
    ];

    public static ContentSafetyReport Scan(string content)
    {
        var matched = SuspiciousPatterns.Where(p => p.Pattern.IsMatch(content)).Select(p => p.Label).ToList();
        return new ContentSafetyReport(matched.Count > 0, matched);
    }
}
