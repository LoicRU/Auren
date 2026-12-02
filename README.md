# AUREN

**A local-first, security-first personal AI assistant core for .NET 8.**

![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4)
![C#](https://img.shields.io/badge/language-C%23-239120)
![Dependencies](https://img.shields.io/badge/NuGet%20dependencies-0-brightgreen)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

AUREN runs on your machine and keeps you in control. Every tool call and
model call goes through a central policy engine and an audit log, secrets
are encrypted at rest, and a kill switch or an "emergency freeze"
(zero-cloud mode) can cut everything off at any time. It routes between
local models (Ollama) and cloud models (Anthropic), remembers context
across sessions, manages your files, email and calendar, and controls
Windows natively, all without a single NuGet dependency.

AUREN is built capability by capability from a 326-item design manual
(not included here). About a third of them (112 of 326) are implemented,
wired together and covered by tests. See [`ROADMAP.md`](ROADMAP.md) for
the full list of capabilities and their status, [`STATUS.md`](STATUS.md)
for the current state and [`docs/JOURNAL.md`](docs/JOURNAL.md) for the
detailed, per-capability development journal (in French).

> **Status:** personal project, work in progress. Not production software.

## Highlights

- **Multi-process architecture.** A Core supervisor launches and watches
  child processes (session agent, audio, tools) over typed, length-framed
  named-pipe IPC, with heartbeat watchdog and crash recovery.
- **Policy engine and audit.** Deny-by-default policy engine with a risk
  matrix and temporary/session/permanent grants. A model that *proposes*
  a tool call never authorizes it by itself. Hash-chained audit log and
  action receipts. Universal undo where possible.
- **Safety switches.** A global kill switch, scoped kill switches per
  plugin/model, and an emergency freeze that structurally removes cloud
  providers from routing.
- **Secrets.** Local encrypted vault (DPAPI on Windows) with key rotation.
  Logs redact secrets automatically, and that can't be turned off.
- **Storage.** Native SQLite with versioned schema, reversible migrations,
  corruption detection and encrypted backups.
- **Model router.** Tiered routing across Anthropic (cloud) and Ollama
  (local) with failover, circuit breakers, cost-aware selection and a
  deterministic, versioned context budget builder.
- **Context engineering.** Relevance scoring, deduplication, hierarchical
  summarization, tool-result compression and token analytics.
- **Memory.** Short-term, episodic, preferences, structured entities
  (projects, people, decisions, goals), conflict resolution,
  consolidation, semantic timeline, personal CRM, config versioning.
- **Files and dev tools.** Scoped file gateway (versions, trash, safe zip
  extraction, quotas, search, storage map, duplicates), repo/git
  inspection, build diagnostics, safe patches with diff preview, secret
  detection.
- **Integrations.** Google and Microsoft email/calendar over OAuth;
  native Windows control (windows, processes, volume, power, screen
  capture, OCR, accessibility tree, UAC broker, Windows Hello); local
  voice with whisper.cpp (STT) and Piper (TTS).
- **Web onboarding UI.** Preview → execute → receipt → undo, command
  palette, settings and adaptive home, built on shared design tokens.

## Repository layout

```
src/
  Auren.Contracts/      Shared contracts: IPC, policy, audit, SQLite, routing, context, tooling
  Auren.Core/           Supervisor and host wiring everything together
  Auren.SessionAgent/   Child process: session agent
  Auren.Audio/          Child process: speech-to-text / text-to-speech
  Auren.Tools/          Child process: tools
  Auren.Secrets/        Encrypted secrets vault and key ring
  Auren.Memory/         Memory stores
  Auren.Files/          File gateway, search, quotas, storage map
  Auren.DevTools/       Repo/git inspection, build diagnostics, patches
  Auren.EmailCalendar/  Google / Microsoft OAuth email and calendar
  Auren.Windows/        Native Windows integrations
  Auren.Onboarding/     ASP.NET Core onboarding web UI
tests/                  One test project per module (in-house harness, no test framework)
tools/
  Auren.AcceptanceRunner/  Builds everything, runs every test project, prints a Definition-of-Done verdict
docs/                   Journal, setup guide, audits
```

The project has **no NuGet package dependencies**: everything is built on
the .NET base class library.

## Getting started

Requirements: .NET 8 SDK (see [`global.json`](global.json)).

```bash
# Build the solution and run every test suite, with a pass/fail verdict
dotnet run --project tools/Auren.AcceptanceRunner

# Run the Core host demo
dotnet run --project src/Auren.Core

# Run the onboarding web UI
dotnet run --project src/Auren.Onboarding
```

Windows-specific capabilities only run on Windows. Elsewhere they report
themselves as unsupported, as listed in
[`platform-support-matrix.json`](platform-support-matrix.json).

### Optional configuration

All credentials are read from environment variables, never from files in
the repository:

| Variable | Used for |
|---|---|
| `ANTHROPIC_API_KEY` | Cloud model tier (Anthropic) |
| `GOOGLE_OAUTH_CLIENT_ID`, `GOOGLE_OAUTH_CLIENT_SECRET`, `GOOGLE_OAUTH_REDIRECT_URI` | Google email/calendar |
| `MICROSOFT_OAUTH_CLIENT_ID`, `MICROSOFT_OAUTH_CLIENT_SECRET`, `MICROSOFT_OAUTH_REDIRECT_URI` | Microsoft email/calendar |
| `AUREN_WHISPER_BIN`, `AUREN_WHISPER_MODEL`, `AUREN_PIPER_BIN`, `AUREN_PIPER_VOICE` | Local voice engines (override auto-detection under `vendor/`) |

A local [Ollama](https://ollama.com) instance is used for the local model
tier when one is running. See [`docs/setup-manual.md`](docs/setup-manual.md)
(in French) for creating the OAuth apps and installing whisper.cpp and Piper.

## Contributing

Contributions are welcome. Start with [`CONTRIBUTING.md`](CONTRIBUTING.md),
then pick a capability from the [roadmap](ROADMAP.md) or an issue labelled
`good first issue`.

## License

[MIT](LICENSE)
