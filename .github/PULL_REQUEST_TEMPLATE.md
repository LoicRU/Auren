## What and why

<!-- What this changes, and the capability number(s) if any. Link the issue: "Closes #..." -->

## How it was tested

<!-- Which suites you ran (dotnet run --project tools/Auren.AcceptanceRunner) and their result. -->

## Checklist

- [ ] Tool and model calls still go through `PolicyEngine` + `AuditLog`
- [ ] No secret can reach a log, an error message or a report
- [ ] No new NuGet dependency
- [ ] Tests added or updated (nominal, refusal, failure/degraded, observability)
- [ ] `STATUS.md` / `ROADMAP.md` updated if a capability changed status
