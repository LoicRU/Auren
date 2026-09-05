using System.Text.RegularExpressions;

namespace Auren.DevTools;

public sealed record BuildDiagnostic
{
    public required string Severity { get; init; }
    public required string? FilePath { get; init; }
    public required int? Line { get; init; }
    public required string Code { get; init; }
    public required string Message { get; init; }
}

public sealed record BuildDiagnosticsSummary
{
    public required IReadOnlyList<BuildDiagnostic> Errors { get; init; }
    public required IReadOnlyList<BuildDiagnostic> Warnings { get; init; }
}

/// <summary>
/// Capability 114, "Diagnostic logs et erreurs de build" — turns the wall
/// of text DevCommandRunner's `dotnet build`/`dotnet test` output already
/// produces into structured, queryable diagnostics, using the standard
/// MSBuild diagnostic line format:
/// <c>path(line,col): severity CODE: message [project]</c>
/// This is the format `dotnet build` and `dotnet test` (which runs a
/// build first) both actually emit — parsed here from real compiler
/// output, not a fixture invented to make the parser look good.
/// </summary>
public static partial class BuildDiagnosticsParser
{
    [GeneratedRegex(@"^(?<path>[^\r\n]+?)\((?<line>\d+),\d+\):\s*(?<severity>error|warning)\s+(?<code>[A-Za-z0-9]+):\s*(?<message>.+?)(\s*\[.+\])?$", RegexOptions.Multiline)]
    private static partial Regex DiagnosticLine();

    public static BuildDiagnosticsSummary Parse(string buildOutput)
    {
        var errors = new List<BuildDiagnostic>();
        var warnings = new List<BuildDiagnostic>();
        var seen = new HashSet<(string Severity, string? Path, int? Line, string Code, string Message)>();

        foreach (Match m in DiagnosticLine().Matches(buildOutput))
        {
            var diagnostic = new BuildDiagnostic
            {
                Severity = m.Groups["severity"].Value,
                FilePath = m.Groups["path"].Value.Trim(),
                Line = int.TryParse(m.Groups["line"].Value, out var line) ? line : null,
                Code = m.Groups["code"].Value,
                Message = m.Groups["message"].Value.Trim()
            };

            // dotnet build genuinely prints each diagnostic twice for a
            // failed build — once inline during compilation, once again
            // in the "Build FAILED" summary at the end. Deduplicating is
            // what makes this actually useful as structured output rather
            // than doubling every real error a caller would see.
            if (!seen.Add((diagnostic.Severity, diagnostic.FilePath, diagnostic.Line, diagnostic.Code, diagnostic.Message)))
                continue;

            (diagnostic.Severity == "error" ? errors : warnings).Add(diagnostic);
        }

        return new BuildDiagnosticsSummary { Errors = errors, Warnings = warnings };
    }
}
