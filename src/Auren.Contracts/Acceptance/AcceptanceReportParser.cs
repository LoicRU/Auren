using System.Text.RegularExpressions;

namespace Auren.Contracts.Acceptance;

/// <summary>
/// Capability 030, "Tests d'acceptation et Definition of Done
/// automatisée" — the parsing half. Every *.Tests project in this repo
/// prints the same convention: one line per test, "[PASS] name — detail"
/// or "[FAIL] name — detail". This turns that text into structured
/// results without ever touching a process, which is what makes it
/// genuinely unit-testable rather than only verifiable by actually
/// running the whole test matrix.
/// </summary>
public static partial class AcceptanceReportParser
{
    [GeneratedRegex(@"^\[(PASS|FAIL)\]\s(.+?)(?:\s—\s(.*))?$")]
    private static partial Regex ResultLine();

    public static IReadOnlyList<TestCaseResult> ParseTestCases(string stdout)
    {
        var results = new List<TestCaseResult>();
        foreach (var rawLine in stdout.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            var match = ResultLine().Match(line);
            if (!match.Success) continue;

            var passed = match.Groups[1].Value == "PASS";
            var name = match.Groups[2].Value.Trim();
            var detail = match.Groups[3].Success && match.Groups[3].Value.Length > 0 ? match.Groups[3].Value.Trim() : null;
            results.Add(new TestCaseResult(name, passed, detail));
        }
        return results;
    }

    /// <summary>
    /// A suite counts as passed only if the process exited cleanly (0),
    /// didn't time out, at least one test case was actually parsed (an
    /// empty result set is not "nothing to report", it's evidence
    /// something upstream broke output parsing), AND every parsed case
    /// passed. Any single one of those conditions failing is enough —
    /// e.g. a process that crashes after printing a few PASS lines still
    /// exits non-zero and must count as a suite failure regardless of
    /// what those lines said.
    /// </summary>
    public static SuiteResult BuildSuiteResult(string suiteName, string stdout, int exitCode, TimeSpan duration, bool timedOut)
    {
        var tests = ParseTestCases(stdout);
        var passedCount = tests.Count(t => t.Passed);
        var passed = !timedOut && exitCode == 0 && tests.Count > 0 && tests.All(t => t.Passed);

        return new SuiteResult
        {
            Name = suiteName,
            Passed = passed,
            TestsPassed = passedCount,
            TestsTotal = tests.Count,
            ExitCode = exitCode,
            Duration = duration,
            TimedOut = timedOut,
            Tests = tests
        };
    }
}
