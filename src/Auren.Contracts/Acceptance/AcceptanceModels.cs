namespace Auren.Contracts.Acceptance;

public sealed record TestCaseResult(string Name, bool Passed, string? Detail);

public sealed record SuiteResult
{
    public required string Name { get; init; }
    public required bool Passed { get; init; }
    public required int TestsPassed { get; init; }
    public required int TestsTotal { get; init; }
    public required int ExitCode { get; init; }
    public required TimeSpan Duration { get; init; }
    public required bool TimedOut { get; init; }
    public required IReadOnlyList<TestCaseResult> Tests { get; init; }
}

public sealed record AcceptanceReport
{
    public required DateTimeOffset GeneratedAtUtc { get; init; }
    public required string CorrelationId { get; init; }
    public required bool BuildSucceeded { get; init; }
    public required TimeSpan BuildDuration { get; init; }
    public required bool AllPassed { get; init; }
    public required IReadOnlyList<SuiteResult> Suites { get; init; }
}
