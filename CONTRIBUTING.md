# Contributing to AUREN

Thanks for your interest! AUREN is a personal project, but contributions
are welcome: bug reports, fixes, tests, documentation and new capabilities.

## Where to start

- **[ROADMAP.md](ROADMAP.md)** lists all 326 planned capabilities with
  their priority and status. Anything marked ⬜ Planned or 🟡 Partial is
  open.
- **[docs/DESIGN_MANUAL.md](docs/DESIGN_MANUAL.md)** is the design manual
  in English: what each capability is expected to do, with its security,
  test and "done" requirements. Read the relevant entry before writing code.
- **Issues labelled [`good first issue`](https://github.com/LoicRU/Auren/labels/good%20first%20issue)
  or [`help wanted`](https://github.com/LoicRU/Auren/labels/help%20wanted)**
  are scoped and ready to pick up.
- **[STATUS.md](STATUS.md)** explains what is done, tested and blocked,
  and why.

For anything bigger than a small fix, **open an issue first** so the
scope can be agreed before you write code.

## Build and test

Requirements: the .NET 8 SDK (pinned in [`global.json`](global.json)).
No NuGet package is needed.

```bash
# Builds the whole solution, runs every test project, prints a
# "Definition of Done: PASS/FAIL" verdict and writes acceptance-report.json
dotnet run --project tools/Auren.AcceptanceRunner

# Run a single test project
dotnet run --project tests/Auren.Memory.Tests --no-launch-profile
```

Notes:

- Windows-only capabilities report `platform_not_supported` on other
  systems instead of failing; their tests account for that.
- `Auren.Audio.Tests` needs the local voice engines under `vendor/`
  (see [`docs/setup-manual.md`](docs/setup-manual.md)); without them, the
  STT/TTS round-trip tests fail.
- If repeated builds exhaust memory, set
  `DOTNET_CLI_USE_MSBUILD_SERVER=0` and `MSBUILDDISABLENODEREUSE=1`.

## Project conventions

**No dependencies.** Everything is built on the .NET base class library.
Don't add NuGet packages (including test frameworks) without discussing
it in an issue first.

**In-house test harness.** Test projects don't use xUnit/NUnit. Each one
is a console app: a test is a function returning `(bool passed, string
detail)`, registered in `Program.cs` with a descriptive name, and the
process exits non-zero if any test fails. Follow the existing style:

```csharp
{
    var (passed, detail) = TestSomethingNominal();
    results.Add(("area: what is verified, in plain words", passed, detail));
}
```

Tests check the *real effect* (file contents, database rows, process
state), not only a return code. Each capability is expected to cover:
a nominal case, a permission refusal with no side effect, a
crash/timeout/degraded case, and observability (redacted logs,
`correlation_id`, receipts where relevant).

**One responsibility per file.** Classes live under `src/Auren.*/`, are
small, and are named after what they do. Each class comment cites the
capability number(s) it implements (for example `Capability 057`).

## Invariants: never bypass these

These are security properties of the product, not style preferences.
A pull request that weakens one of them will not be merged.

- **Policy Engine and audit.** Every tool invocation and model call goes
  through `PolicyEngine.Evaluate` and `AuditLog`. A model *proposing* a
  call never authorizes it (`AgentOrchestrator`, `ToolCaller`).
  `FileScopePolicy` stays an independent second barrier for files.
- **Secrets.** API keys and tokens are never logged, never put in an
  error message, never written to a report. Credentials come from
  environment variables only.
- **Zero-cloud mode.** `EmergencyFreeze` structurally removes cloud
  providers from the `ModelRouter`'s eligible set. Never add a path that
  bypasses this filter.
- **Deterministic context budget.** `ContextBudgetBuilder` is
  deterministic and versioned (`SchemaVersion`): the same request must
  produce the same plan, and any change to an existing plan bumps the
  version.
- **No silent downgrades.** Don't replace a planned capability with a
  simplified version without saying so; document the gap in `STATUS.md`
  instead.

## Commits and pull requests

- Commit messages follow [Conventional Commits](https://www.conventionalcommits.org/):
  `feat(memory): add episodic memory store (070)`, `fix(windows): …`,
  `test(files): …`, `docs: …`. Mention the capability number when there
  is one.
- Keep pull requests focused: one capability or one fix per PR.
- Before opening a PR, run `dotnet run --project tools/Auren.AcceptanceRunner`
  and say in the description which suites you ran and their result.
- Update `STATUS.md` (and `ROADMAP.md` if a capability changes status).

## Reporting a security issue

Please don't open a public issue for a vulnerability. Use GitHub's
[private vulnerability reporting](https://github.com/LoicRU/Auren/security/advisories/new)
instead.

## License

By contributing, you agree that your contributions are licensed under the
[MIT License](LICENSE).
