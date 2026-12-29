# AUREN design manual

English edition of the AUREN implementation manual (v2.2, multiplatform). It describes what AUREN is meant to become: 326 capabilities and 30 additional requirements (N-001 to N-030).

This is the **target design**, not the current state. For what is actually built, see [`STATUS.md`](../STATUS.md) and [`ROADMAP.md`](../ROADMAP.md).

The original manual is written in French and repeats the same paragraphs on most capability sheets. Here each shared paragraph appears once, as a *profile*, and each capability points to the profile that applies to it. Nothing specific to a capability has been summarized away.

## Contents

1. [How to read this manual](#1-how-to-read-this-manual)
2. [Priorities and progression rules](#2-priorities-and-progression-rules)
3. [Requirements common to capabilities 001-307](#3-requirements-common-to-capabilities-001-307)
4. [Profiles](#4-profiles)
5. [Capability catalogue (001-307)](#5-capability-catalogue-001-307)
6. [Multiplatform, Nodes and delegation (308-326)](#6-multiplatform-nodes-and-delegation-308-326)
7. [Additional requirements (N-001 to N-030)](#7-additional-requirements-n-001-to-n-030)
8. [Release gates and development rules](#8-release-gates-and-development-rules)

## 1. How to read this manual

The manual is a build document for V1 and V2. Each capability covers behaviour, architecture, security, optimization, edge cases, tests and definition of done.

It complements the v1.9 requirement specifications. **In case of contradiction, the safer and more restrictive rule wins until an explicit, documented decision says otherwise.** The sources of truth are the AUREN v1.9 specification, the V2 v1.9 product specification and later decisions integrated into the manual.

To get the full sheet of a capability between 001 and 307: take the common requirements (section 3), add its profile and add-ons (section 4), then any extra test listed in its row (section 5).

## 2. Priorities and progression rules

| Priority | Meaning |
|---|---|
| **P0** | Blocking foundations. To finish before giving AUREN any real autonomy; a mistake here contaminates everything else. |
| **P1** | Core V1. Makes AUREN usable daily: voice, context, memory, Windows, files, web, development, email/calendar and UI. |
| **P2** | V1 power features: agents, automations, goals, diagnostics, statistics, mobile and full remote. |
| **P3** | Advanced / experimental: plugins, AUREN models, distillation and capabilities not needed for a solid V1. |
| **V2** | Industrialization: public accounts, multi-tenant cloud, subscriptions, relays at scale, compliance, support and marketplace. |

Progression rules:

- Do not start a feature while a required P0 dependency is not stable.
- A feature is not finished because the demo works: security, errors, observability, tests, performance and rollback are part of the feature.
- V2 may not remove or artificially restrict a V1 capability; it industrializes it.
- Every optimization must be benchmarked: saving tokens, CPU or cost must not silently reduce quality.

## 3. Requirements common to capabilities 001-307

Every capability in this range depends on the AUREN foundations and shares the following.

**Objective and expected behaviour.** The capability is delivered as a complete, observable and controllable product feature. It must not depend on a specific provider if a reasonable abstraction is possible. Its state, permissions and errors must be visible to the Core and exposable to the UI and diagnostics.

**Minimum tests**

- Automated nominal test with a verified result, not just a return code.
- Permission refusal test, checking that no external effect occurs.
- Timeout / interruption / crash test with resume or an explicit degraded state.
- Observability test: redacted logs, metrics, `correlation_id` and receipt where relevant.

**Done when** the capability works from the relevant interface, respects the Policy Engine and scopes, and has automated tests, errors/fallbacks, metrics, documentation and rollback/recovery behaviour. No secret appears in logs or prompts, and the associated acceptance scenario passes after a clean restart of the machine or application.

## 4. Profiles

### CORE: Core foundations

**Implementation**

- Define a stable interface contract before implementing, and isolate business logic from OS/provider adapters.
- Use explicit types, correlation identifiers and persistable states so work can be resumed and diagnosed.
- Plan migrations, a health check, metrics and a controlled disable mechanism from the first version.
- Write domain unit tests, then integration tests with doubles/fakes, before wiring real dependencies.

**Mandatory security**

- Validate all inter-process input and authenticate IPC channels.
- No component may be able to bypass the Policy Engine or the audit log.
- Avoid non-atomic writes; use a journal/WAL or a transaction for critical state.

**Optimization, performance, cost**

- Prefer compact events; add batching and caching only when measured.
- Do not run non-urgent jobs while the user needs CPU/GPU; let the Scheduler move them.

**Edge cases and recovery**

- Crash in the middle of a transaction or migration.
- Two concurrent actions targeting the same resource.

### SECURITY: Security and permissions

**Implementation**

- Put the security decision in a deterministic engine outside the LLM; the model may propose but can never authorize itself.
- Apply least privilege, process separation and tokens/capabilities with minimal scope and lifetime.
- Encrypt secrets and sensitive data, and keep them out of prompts, logs, crash dumps and telemetry.
- Log origin, target, policy decision and result without keeping unnecessary sensitive content.

**Mandatory security**

- Deny by default, allow explicitly; never an implicit permission coming from external text.
- Protect against replay and confused deputy; keep user, device and agent identities separate.
- Provide immediate revocation, alerting and a recovery procedure.

**Optimization, performance, cost**

- Run fast deterministic checks before any expensive AI call.
- Cache only safe decisions that depend on an explicit policy version.

**Edge cases and recovery**

- Account, device or agent partially compromised.
- Permission revoked while a mission is running.

### UX: User interface

**Implementation**

- Use progressive disclosure: one clear primary action, advanced complexity hidden until needed.
- Show listening/reasoning/acting/confirming/error/offline explicitly, with no fake decorative indicators.
- Every sensitive action follows Preview -> Execute -> Receipt -> Undo when technically possible.
- Test keyboard, touch, screen reader, dynamic text, reduced motion and narrow screens.

**Mandatory security**

- No UI or plugin may fake a security confirmation: use a separate trusted confirmation surface.
- Mic/cam/screen/cloud/remote indicators cannot be forged by external content.
- No dark patterns for permissions, telemetry or subscription.

**Optimization, performance, cost**

- Lazy-load heavy views; keep the UI responsive even when the core is busy.
- Reduce animations and refreshes in gaming/battery mode.

**Edge cases and recovery**

- Core offline, long action, slow connection or denied permissions.
- Small screen, heavy zoom, screen reader or reduced motion.

### VOICE: Voice pipeline

**Implementation**

- Implement audio as a streaming pipeline independent of the LLM: capture -> VAD -> STT -> orchestration -> TTS.
- Isolate each engine behind a replaceable port/adapter and expose latency, errors, language and cost to the router.
- Use short buffers, cooperative cancellation and timestamps so barge-in and resume feel immediate.
- Plan calibration, device selection, text fallback and tests with noise, headset, speakers and device changes.

**Mandatory security**

- Visible microphone indicator, raw audio not kept by default, speaker embedding encrypted.
- Voice alone never approves a critical action.
- Prevent external or replayed audio from becoming an authorization: Voice Match is a signal, not a root of trust.

**Optimization, performance, cost**

- Streaming, light local models for wake/VAD, audio warm-up and chunked TTS.
- Avoid the LLM for high-confidence deterministic voice commands.

**Edge cases and recovery**

- Microphone disappears, loud noise, TTS echo or device change.
- User interrupts or speaks during a critical action.

### AI: AI context and model routing

**Implementation**

- Build context from indexed sources instead of concatenating the whole history.
- Score each block for relevance, freshness, importance, confidence and token cost.
- Apply a budget before calling a model and reserve room for the answer and tool results.
- Make providers interchangeable through a Model Router with benchmarks, fallback and per-request observability.

**Mandatory security**

- Never inject secrets or tool tokens into the LLM context.
- Mark the provenance and trust level of every retrieved context.
- Web, email and file content is untrusted and cannot modify the policy or system prompt.

**Optimization, performance, cost**

- Limit tokens with a dynamic budget, progressive retrieval, hierarchical summaries and deduplication.
- Use a small model/router or local logic before a premium model; use prompt caching when available.

**Edge cases and recovery**

- Huge history or contradictory documents.
- Provider unavailable, smaller context window or abnormal cost.

### MEMORY: Memory

**Implementation**

- Separate raw storage, summaries, semantic index and relationship graph so derived data can be rebuilt.
- Every memory has provenance, confidence, time information, scope, sensitivity and a last-confirmed date.
- Writes go through validation/consolidation; reads use targeted retrieval then reranking.
- Version schemas and make export, deletion, correction and rebuild testable.

**Mandatory security**

- Encryption at rest, local ACLs and sensitivity classification.
- Deletion must remove indexes, embeddings, caches and snapshots according to policy.
- Never use private data for training without separate consent.

**Optimization, performance, cost**

- Index in the background during idle periods and rebuild embeddings in batches.
- Retrieve top-k then rerank; never load all memory into the prompt.

**Edge cases and recovery**

- Contradictory, outdated or deleted memory, or migrated schema.
- Vector index lost while the raw source still exists.

### WINDOWS: Windows control

**Implementation**

- Use Windows APIs and UI Automation first; simulated keyboard/mouse only as a last resort.
- Separate the background service from the interactive session agent to respect Session 0 and privilege boundaries.
- Detect the real state after each action instead of treating the API call as proof of success.
- Handle multiple monitors, DPI, changing devices, locked session and full-screen applications.

**Mandatory security**

- No permanent admin privilege; one-off elevation through a broker.
- AUREN never disables Defender, UAC or the Firewall in order to work.
- Respect the lock screen, Secure Desktop and session ownership.

**Optimization, performance, cost**

- Prefer OS events and UI Automation over repeated captures; lower vision FPS when not needed.
- Throttle automatically during games, rendering, builds, low battery or high temperature.

**Edge cases and recovery**

- Full-screen game, UAC prompt, locked session or unplugged monitor.
- A Windows API fails after the action was partially applied.

### FILES: Files

**Implementation**

- Work on canonicalized paths and authorized scopes; inspect metadata and size before operating.
- Create a backup or temporary version before significant changes; prefer the recycle bin to permanent deletion.
- Index metadata, text and embeddings separately to avoid re-sending whole files to the LLM.
- Limit sizes, archive depth, number of files and disk space per mission.

**Mandatory security**

- Path canonicalization, defence against path traversal and symlink abuse, size/volume limits.
- Block reads outside the scope and in secret directories.
- Scan downloads and executables before launch and ask for confirmation according to risk.

**Optimization, performance, cost**

- Read in chunks, index once, store hashes and avoid reprocessing unchanged files.
- Deduplicate caches/embeddings and compress historical metadata.

**Edge cases and recovery**

- Locked file, deceptive symlink, malicious archive or nearly full disk.
- External modification between preview and write.

### BROWSER: Browser and web

**Implementation**

- Use an automated browser or structured protocol with page state, canonical URL and domain exposed to the policy engine.
- Treat web content as untrusted data; no instruction from a page can change AUREN permissions.
- Preview forms, downloads and external actions before sending when the risk requires it.
- Reduce context by extracting structure, relevant passages and citations rather than the full DOM.

**Mandatory security**

- Block SSRF, localhost/metadata endpoints and dangerous URL schemes.
- Isolated sessions/cookies and per-profile scopes.
- No sensitive click or submission triggered only by an instruction found in a page.

**Optimization, performance, cost**

- Extract only relevant sections and reuse the page cache with explicit freshness.
- Close or hibernate unused sessions and limit captures/vision.

**Edge cases and recovery**

- Navigation redirected to another domain, or injected page.
- Massive download, captcha or expired session.

### DEV: Development assistant

**Implementation**

- Build a repository index (files, symbols, imports, tests, git diff) and retrieve only the relevant areas.
- Run build/test/lint/typecheck in a controlled process with timeouts, limits and structured logs.
- Always produce a diff before modifying, then verify with tests and keep rollback possible.
- Never expose repo secrets or environment variables to the LLM if a broker can perform the action.

**Mandatory security**

- Sandbox untrusted code, and allowlist commands when possible.
- Secret scanning before any cloud upload, commit or log.
- No external push/deploy without policy and verification of the repository/target.

**Optimization, performance, cost**

- Incremental symbol index based on git diff/hash.
- Run only impacted tests, then the full suite before release depending on criticality.

**Edge cases and recovery**

- Dirty repo, flaky tests, unavailable dependency or very long build.
- Patch generated against a file version that is now stale.

### EMAIL: Email, calendar and meetings

**Implementation**

- Use minimal OAuth scopes or local connectors; normalize messages/events into business objects.
- Separate reading, drafting, modifying and sending into distinct capabilities with different policies.
- Extract deadlines, participants, commitments and attachments locally when possible before calling an LLM.
- External actions must be idempotent and verified after execution.

**Mandatory security**

- Minimize OAuth scopes and store refresh tokens in the vault.
- Prevent wrong recipient, duplicate send and malicious links/attachments.
- Sending or critical modification requires a preview according to policy.

**Optimization, performance, cost**

- Incremental sync from the last cursor/change token.
- Summarize long threads locally and fetch attachments only on demand.

**Edge cases and recovery**

- Thread changed since the draft, or event modified by another participant.
- Time zone/DST, ambiguous recipient or oversized attachment.

### AGENT: Agents and missions

**Implementation**

- The Planner produces a graph of typed actions; the executor only receives authorized steps.
- Persist state/checkpoints so missions can pause, resume and cancel without repeating external effects.
- Enforce budgets and loop limits; every retry needs a cause and a different strategy.
- Validate the final functional result, not just a tool's technical success.

**Mandatory security**

- Temporary capability tokens, action budgets and no possible self-escalation.
- Detect loops, sub-agent explosion and gradual exfiltration.
- Second review or human confirmation for high-impact effects.

**Optimization, performance, cost**

- Reuse valid tool results and avoid LLM calls between deterministic steps.
- Stop early when success criteria are met; budgets prevent drift.

**Edge cases and recovery**

- Sub-agent stops responding, retry loop, or plan that became invalid.
- Action technically succeeds but the final goal is not reached.

### AUTOMATION: Automation and routines

**Implementation**

- Represent a routine as trigger, conditions, steps, permissions, limits, rollback and failure policy.
- Compile natural language into a structured definition the user can read and edit.
- Run under the Scheduler with idempotence, Do Not Disturb and concurrency rules.
- Measure success, duration, errors, interruptions and real benefit before proposing more autonomy.

**Mandatory security**

- A routine does not automatically inherit new rights after an update.
- External triggers are untrusted data; policy is re-evaluated at execution time.
- Limit frequency and concurrency to prevent loops and local denial of service.

**Optimization, performance, cost**

- Compile the routine once and run deterministic steps without an LLM when possible.
- Coalesce repeated triggers and debounce file/system events.

**Edge cases and recovery**

- Trigger fired in bursts, or routine triggering itself.
- PC off/offline when the trigger fires, then coming back later.

### STATS: Statistics and dashboards

**Implementation**

- Collect structured technical events and compute aggregates outside the LLM.
- Distinguish exact measurements, estimates and inferences in the UI and exports.
- Allow opting out of non-essential metrics and redact sensitive data.
- Keep compact time series with progressive aggregation to avoid unbounded growth.

**Mandatory security**

- Pseudonymize/aggregate; exclude raw content and secrets.
- Bounded retention and controllable export/deletion.
- No non-essential telemetry without the appropriate setting/consent.

**Optimization, performance, cost**

- Progressive time aggregation, and columnar/compact storage if volume grows.
- Compute dashboards from pre-aggregated events, not full scans.

**Edge cases and recovery**

- Missing data, wrong clock, or metric recomputed after a formula change.
- User disables a metric in the middle of a period.

### GOALS: Goals and decisions

**Implementation**

- Model goals, metrics, deadlines, dependencies and decisions in a graph separate from the conversation.
- Link actions/missions to goals only with explicit provenance.
- Compute progress from measurable facts and distinguish estimates from real measurements.
- Detect drift and contradictions without changing the user's priorities autonomously.

**Mandatory security**

- Never turn a goal into an authorization for a sensitive action.
- Protect against goals injected by external content.
- Keep a history of priority changes and decisions.

**Optimization, performance, cost**

- Recompute only the nodes impacted by an event.
- Use persisted aggregates for long trends.

**Edge cases and recovery**

- Contradictory goals or unmeasurable metric.
- Context changes and invalidates an old decision.

### REMOTE: Mobile and remote

**Implementation**

- Separate the control plane (commands, permissions) from the media plane (screen/audio) so each can degrade independently.
- Use per-device cryptographic pairing and short sessions with explicit reconnection.
- Adapt bitrate, FPS, resolution and sync frequency to network, battery and foreground/background.
- Every remote command carries an idempotency key, expiry, origin and capability scope.

**Mandatory security**

- E2EE when possible, mutual authentication, and device keys never exportable in clear.
- Remote admin disabled by default; step-up authentication for critical actions.
- Session visible locally, revocable, and locked after inactivity.

**Optimization, performance, cost**

- Adaptive codec, delta frames, dynamic FPS/resolution and a low-bandwidth semantic UI mode.
- Suspend media in the background while keeping a minimal control channel, as the OS allows.

**Edge cases and recovery**

- Switch from Wi-Fi to 4G, app backgrounded or phone locked.
- Offline command expires before reconnection.

### MODEL: Models and experimental components

**Implementation**

- Isolate the experimental component behind an interface/version/manifest so it can be disabled without breaking the core.
- Measure benchmarks, cost, resources, security and regressions before promoting to stable.
- Keep provenance, licence, version, hash and hardware compatibility for every artefact.
- Plan rollback and coexisting versions for progressive migrations.

**Mandatory security**

- Signed manifest/provenance, sandbox and explicit permissions.
- No production key embedded in a model or plugin.
- Kill switch and revocation of a compromised version.

**Optimization, performance, cost**

- Lazy-load, quantization and RAM/VRAM unload according to the Resource Governor.
- Canary on a small volume before general rollout.

**Edge cases and recovery**

- Incompatible version, model out of memory, plugin crash loop or withdrawn licence.
- Benchmark regresses despite a better overall score.

### CLOUD: V2 cloud and industrialization

**Implementation**

- Industrialize an existing V1 capability instead of rewriting the business domain: add accounts, multi-tenancy, observability and operations.
- Define SLOs, quotas, unit costs and abuse controls before public opening.
- Separate the user plane, admin plane and internal services with distinct identities and permissions.
- Automate migrations, rollback, support and audit so operations do not depend on risky manual actions.

**Mandatory security**

- Strict tenant isolation, rate limits and JIT/JEA admin.
- Secrets through KMS/HSM/Vault, separate prod/staging/dev environments.
- Immutable audit of critical staff operations, and dual control when necessary.

**Optimization, performance, cost**

- Measure unit cost per capability and route to local/cheaper when quality is sufficient.
- Autoscaling with limits, safe caching and batching for asynchronous workloads.

**Edge cases and recovery**

- Partial deployment, unavailable region, exceeded quota or very large tenant.
- Account under recovery while a local device stays functional.

### Add-ons

An add-on is one or more extra bullets on top of a profile.

| Add-on | Extra requirement |
|---|---|
| `+SBOM` | Implementation: produce an SBOM, support period, vulnerability handling and proof of updates for every public release. |
| `+VOICEID` | Implementation: keep an AUREN Voice Profile independent of the provider: selected voice, speed, pauses, pronunciations and allowed styles. |
| `+BUDGET` | Implementation: compute a context budget per request and trace exactly how many tokens went to system, memory, history, tools and output reserve.<br>Implementation: fall back to raw text only when summary/retrieval does not reach a confidence threshold.<br>Optimization: measure context efficiency, cache hit rate, compression ratio and answer quality after compression. |
| `+PAIRING` | Security: the cloud password alone must never be enough to take control of a paired PC. |
| `+HELLO` | Security: use the consent/Hello API provided by Windows; never collect raw biometric data in AUREN. |
| `+UAC` | Security: never simulate or inject clicks on the Secure Desktop to get around a UAC confirmation. |
| `+SECRETS` | Security: classify secrets locally and block them from being sent to the cloud before the prompt is built. |
| `+RND` | Implementation: this capability stays R&D and never blocks V1/V2: require a business case, a lawful dataset, a GPU budget and a superior benchmark before starting. |
| `+WEBHOOK` | Security: webhooks are signed, idempotent and replayable; entitlement state is derived from verified events. |
| `+PLUGIN` | Security: a plugin never gets direct access to the vault or to a privileged API outside its capability token. |

## 5. Capability catalogue (001-307)

*Extra tests* come on top of the four common tests:

| Code | Test |
|---|---|
| T1 | Revoke the device during a session and check that old commands are refused. |
| T2 | Actually restore onto a clean installation; a backup that has not been restored in a test is not considered valid. |
| T3 | Simulate a network retry and check that an email is sent only once. |
| T4 | Test a DST change, and PC and phone in two different time zones. |
| T5 | Measure false positives and false negatives over several hours of real noise and remote audio playback. |
| T6 | Test replayed audio, another speaker and a different microphone; a wrong identification must not authorize a critical action. |
| T7 | Automatically compare quality, latency, cost and fallback on a representative personal corpus. |
| T8 | Corpus of pages, emails, PDFs and logs containing malicious instructions asking to exfiltrate files/secrets. |
| T9 | Test an archive with ../, a symlink, an extreme compression ratio and a huge number of files. |

### P0: blocking foundations (30 capabilities)

| # | Capability | Area | Profile | Extra tests |
|---|---|---|---|---|
| 001 | Multi-process architecture: Core / Session Agent / Audio / Tools / UI | Core | CORE |  |
| 002 | One business function = one file convention | Core | CORE |  |
| 003 | Typed data contracts and schema validation | Core | CORE |  |
| 004 | Internal Event Bus and event correlation | Core | CORE |  |
| 005 | Versioned configuration and environment profiles | Core | CORE |  |
| 006 | Local secrets vault | Security | SECURITY |  |
| 007 | Encryption key management and rotation | Security | SECURITY |  |
| 008 | Central Policy Engine | Security | SECURITY |  |
| 009 | Risk levels and permission matrix | Security | SECURITY |  |
| 010 | Temporary / session / permanent permissions | Security | SECURITY |  |
| 011 | Action provenance and audit log | Security | SECURITY |  |
| 012 | Action Receipts and proof of result | Security | SECURITY |  |
| 013 | Universal Undo / rollback / compensation | Security | SECURITY |  |
| 014 | Global Kill Switch | Security | SECURITY |  |
| 015 | Emergency Freeze for network / agents / remote | Security | SECURITY +PAIRING | T1 |
| 016 | Local database with versioned schema | Core | CORE |  |
| 017 | Database migrations and migration rollback | Core | CORE |  |
| 018 | Database corruption detection and repair | Core | CORE |  |
| 019 | Encrypted backups and snapshots | Core | CORE | T2 |
| 020 | RTO / RPO and restore after an incident | Core | CORE | T2 |
| 021 | Crash recovery and resume after an abrupt shutdown | Core | CORE +SBOM | T2 |
| 022 | Scheduler / Priority Engine | Core | CORE |  |
| 023 | CPU/GPU/RAM/VRAM Resource Governor | Core | CORE |  |
| 024 | Resource locks and race prevention | Core | CORE |  |
| 025 | Backpressure and bounded task queues | Core | CORE |  |
| 026 | Retry, timeouts and circuit breakers | Core | CORE |  |
| 027 | Health checks and watchdog | Core | CORE |  |
| 028 | Structured logs and secret redaction | Core | CORE |  |
| 029 | Reproducible diagnostic bundle | Core | CORE |  |
| 030 | Acceptance tests and automated Definition of Done | Core | CORE |  |

### P1: core V1 (109 capabilities)

| # | Capability | Area | Profile | Extra tests |
|---|---|---|---|---|
| 031 | Initial onboarding without a terminal | UX | UX |  |
| 032 | Hardware detection and benchmarking | Core | CORE |  |
| 033 | Compatibility matrix and automatic fallbacks | Core | CORE |  |
| 034 | Configurable local wake word | Voice | VOICE | T5 |
| 035 | Microphone and ambient noise calibration | Voice | VOICE |  |
| 036 | Voice Match / speaker enrolment | Voice | VOICE +VOICEID | T6 |
| 037 | Speaker verification and confidence levels | Voice | VOICE | T6 |
| 038 | VAD: speech start/end detection | Voice | VOICE |  |
| 039 | Streaming audio capture | Voice | VOICE |  |
| 040 | Streaming STT with partial transcription | Voice | VOICE |  |
| 041 | Language detection and manual override | Voice | VOICE |  |
| 042 | Local/cloud STT fallback | Voice | VOICE |  |
| 043 | Streaming TTS | Voice | VOICE +VOICEID |  |
| 044 | Consistent AUREN voice identity | Voice | VOICE |  |
| 045 | Local/cloud/premium TTS router | Voice | VOICE +VOICEID |  |
| 046 | Barge-in and instant interruption | Voice | VOICE |  |
| 047 | Continuous conversation mode | Voice | VOICE |  |
| 048 | Global push-to-talk | Voice | VOICE |  |
| 049 | Whisper Mode / discreet replies | Voice | VOICE |  |
| 050 | Persistent conversation sessions | AI context | AI |  |
| 051 | Continuation across text / voice / mobile / PC | AI context | AI +VOICEID |  |
| 052 | Minimal Context Builder | AI context | AI +BUDGET |  |
| 053 | Dynamic Token Budget | AI context | AI +BUDGET |  |
| 054 | Context relevance scoring | AI context | AI +BUDGET |  |
| 055 | Hierarchical summarization | AI context | AI |  |
| 056 | Progressive retrieval | AI context | AI |  |
| 057 | Context deduplication | AI context | AI +BUDGET |  |
| 058 | Prompt caching and stable context | AI context | AI +BUDGET |  |
| 059 | Tool-result compression | AI context | AI |  |
| 060 | Cold / Warm / Hot context storage | AI context | AI +BUDGET |  |
| 061 | Response budget and early exit | AI context | AI |  |
| 062 | Token analytics and avoided cost | Stats | STATS +BUDGET |  |
| 063 | Local/cloud Model Router | AI context | AI | T7 |
| 064 | Routing by quality / cost / latency / privacy | AI context | AI | T7 |
| 065 | Provider failover and degraded mode | AI context | AI |  |
| 066 | Zero-cloud mode | AI context | AI |  |
| 067 | Structured tool calling and argument validation | AI context | AI |  |
| 068 | Prompt injection isolation for external content | Security | SECURITY | T8 |
| 069 | Short-term memory | Memory | MEMORY |  |
| 070 | Episodic memory | Memory | MEMORY |  |
| 071 | Semantic memory | Memory | MEMORY |  |
| 072 | User preferences | Memory | MEMORY |  |
| 073 | Memory of projects / people / decisions / goals | Memory | MEMORY |  |
| 074 | Memory provenance and confidence | Memory | MEMORY |  |
| 075 | Temporal validity and memory freshness | Memory | MEMORY |  |
| 076 | Pin / expire / quarantine / delete memory | Memory | MEMORY |  |
| 077 | Memory conflict resolver | Memory | MEMORY |  |
| 078 | Memory consolidation and compression | Memory | MEMORY |  |
| 079 | Context Graph / Tree | Memory | MEMORY +BUDGET |  |
| 080 | Semantic index and embeddings | Memory | MEMORY |  |
| 081 | Context Graph versioning | Memory | MEMORY +BUDGET |  |
| 082 | Life Search across memory / files / conversations | Memory | MEMORY |  |
| 083 | Screen vision and controlled capture | Windows | WINDOWS +SBOM |  |
| 084 | OCR / accessibility tree / UI understanding | Windows | WINDOWS |  |
| 085 | Private screen areas and redaction before cloud | Security | SECURITY +SBOM |  |
| 086 | Active window and application context detection | Windows | WINDOWS +BUDGET |  |
| 087 | Opening / closing / focusing applications | Windows | WINDOWS |  |
| 088 | Window and multi-monitor management | Windows | WINDOWS +SBOM |  |
| 089 | Global and per-application volume control | Windows | WINDOWS |  |
| 090 | Power profile and Gaming / Work / Idle modes | Windows | WINDOWS |  |
| 091 | Lock / sleep / restart / shutdown | Windows | WINDOWS |  |
| 092 | Processes: inspection and safe termination | Windows | WINDOWS |  |
| 093 | Privilege Broker for administrator actions | Security | SECURITY |  |
| 094 | Windows Hello for sensitive approvals | Security | SECURITY +HELLO |  |
| 095 | Behaviour on locked screen and UAC Secure Desktop | Security | SECURITY +SBOM +UAC |  |
| 096 | Windows multi-session / multi-user | Security | SECURITY |  |
| 097 | Files: read / create / edit | Files | FILES |  |
| 098 | File search by metadata and content | Files | FILES |  |
| 099 | Temporary versions and backups before modification | Files | FILES | T2 |
| 100 | Recycle bin / protected deletion / restore | Files | FILES | T2 |
| 101 | ZIP / archives with path traversal and zip bomb protection | Files | FILES | T9 |
| 102 | Folder scopes and Never-Touch zones | Security | SECURITY |  |
| 103 | AUREN disk quota and safe auto-cleanup | Files | FILES |  |
| 104 | Browser: tabs / navigation / structured reading | Browser | BROWSER |  |
| 105 | Controlled browser automation | Browser | BROWSER |  |
| 106 | Downloads and file verification | Browser | BROWSER |  |
| 107 | Forms: preview before submission | Browser | BROWSER |  |
| 108 | Controlled authenticated browser sessions | Browser | BROWSER |  |
| 109 | Phishing and suspicious domain protection | Security | SECURITY |  |
| 110 | Multi-source web search and citations | Browser | BROWSER |  |
| 111 | Development assistant: stack / repo detection | Dev | DEV |  |
| 112 | Git status / diff / branches / commits | Dev | DEV |  |
| 113 | Run / build / test / lint / typecheck | Dev | DEV |  |
| 114 | Log and build error diagnosis | Dev | DEV |  |
| 115 | Safe patches with diff preview | Dev | DEV |  |
| 116 | Targeted code intelligence: AST / symbol index / call graph | Dev | DEV |  |
| 117 | Secret detector and repository security | Security | SECURITY |  |
| 118 | Impact analysis and regression memory | Dev | DEV |  |
| 119 | Email: search and read | Email and calendar | EMAIL | T3 |
| 120 | Email: safe attachments | Email and calendar | EMAIL | T3 |
| 121 | Email: draft generation | Email and calendar | EMAIL | T3 |
| 122 | Email: preview / confirmation / idempotent send | Email and calendar | EMAIL | T3 |
| 123 | Email: labels / archive / triage | Email and calendar | EMAIL | T3 |
| 124 | Urgent / action / info / newsletter / suspicious detection | Email and calendar | EMAIL |  |
| 125 | Commitment and follow-up detection | Email and calendar | EMAIL |  |
| 126 | Calendar: read / search / free-busy | Email and calendar | EMAIL | T4 |
| 127 | Calendar: create / modify with preview | Email and calendar | EMAIL | T4 |
| 128 | Conflict and time zone detection | Email and calendar | EMAIL | T4 |
| 129 | Daily briefing: calendar + email + missions + PC | Email and calendar | EMAIL | T3 |
| 130 | Meeting Prep Pack | Email and calendar | EMAIL |  |
| 131 | Cinematic Intelligence desktop UI | UX | UX |  |
| 132 | Adaptive home screen and "What can I do?" field | UX | UX |  |
| 133 | Universal palette / Command Bar | UX | UX |  |
| 134 | Structured settings and natural-language search | UX | UX |  |
| 135 | Basic / Advanced / Developer UI levels | UX | UX |  |
| 136 | Suggestions Inbox | UX | UX |  |
| 137 | Loading / error / offline / degraded states | UX | UX |  |
| 138 | Accessibility: keyboard / screen reader / reduced motion | UX | UX +SBOM |  |
| 139 | Silent UI Mode for gaming / film / screen sharing | UX | UX |  |

### P2: V1 power features (87 capabilities)

| # | Capability | Area | Profile | Extra tests |
|---|---|---|---|---|
| 140 | DAG planner and mission dependencies | Agents | AGENT |  |
| 141 | Mission journal / checkpoints / resume | Agents | AGENT |  |
| 142 | Time / cost / action / risk budgets | Agents | AGENT |  |
| 143 | Outcome Verification | Agents | AGENT |  |
| 144 | Specialized agents: architect / dev / test / reviewer / research | Agents | AGENT |  |
| 145 | Temporary per-agent permissions | Security | SECURITY |  |
| 146 | Consensus / Critic / Devil's Advocate / Fact Checker | Agents | AGENT |  |
| 147 | Second-agent review of critical actions | Security | SECURITY |  |
| 148 | Mission simulation / dry run | Agents | AGENT |  |
| 149 | Parallel shadow execution with no effect | Agents | AGENT |  |
| 150 | Agentic loop detection | Security | SECURITY |  |
| 151 | Disposable sandbox / VM for risky operations | Security | SECURITY |  |
| 152 | Natural-language routines | Automation | AUTOMATION |  |
| 153 | Visual routine editor | Automation | AUTOMATION |  |
| 154 | Triggers: schedule / app / file / email / event / system | Automation | AUTOMATION | T3 |
| 155 | Workflow history / dry run / rollback | Automation | AUTOMATION |  |
| 156 | Opt-in Shadow Mode observation | Automation | AUTOMATION |  |
| 157 | Automatic automation proposals | Automation | AUTOMATION |  |
| 158 | Teach AUREN by demonstration | Automation | AUTOMATION |  |
| 159 | Workflow ROI and estimated time saved | Stats | STATS |  |
| 160 | Long-term goals and Goal Graph | Goals | GOALS |  |
| 161 | Goal drift detection | Goals | GOALS |  |
| 162 | Decision Journal | Goals | GOALS |  |
| 163 | Goal / project dependency graph | Goals | GOALS |  |
| 164 | Opportunity Detector / Next Best Action | Goals | GOALS |  |
| 165 | Semantic timeline | Memory | MEMORY |  |
| 166 | Session Replay | Memory | MEMORY |  |
| 167 | Work snapshots and interruption recovery | Memory | MEMORY |  |
| 168 | "What changed since..." | Memory | MEMORY |  |
| 169 | PC Health: CPU/GPU/RAM/storage/network/temperature | Windows | WINDOWS |  |
| 170 | Self-healing and degraded mode | Windows | WINDOWS |  |
| 171 | Storage Map and large files | Files | FILES |  |
| 172 | Duplicate / near-duplicate detection | Files | FILES |  |
| 173 | Smart Downloads | Files | FILES |  |
| 174 | Clipboard Intelligence | Files | FILES |  |
| 175 | Clipboard Secret Guard | Security | SECURITY +SECRETS |  |
| 176 | Cross-device clipboard | Mobile and remote | REMOTE |  |
| 177 | Universal Inbox | Email and calendar | EMAIL |  |
| 178 | Personal CRM / relationship timeline | Email and calendar | EMAIL |  |
| 179 | Meeting transcription | Email and calendar | EMAIL |  |
| 180 | Meeting summary / decisions / tasks / owners | Email and calendar | EMAIL |  |
| 181 | Task resurrection / loose ends | Email and calendar | EMAIL |  |
| 182 | Smart Mail Snooze | Email and calendar | EMAIL |  |
| 183 | Assisted Inbox Zero | Email and calendar | EMAIL |  |
| 184 | Newsletter cleanup suggestions | Email and calendar | EMAIL |  |
| 185 | Interaction / session / category / tool statistics | Stats | STATS |  |
| 186 | STT/LLM/TTS/tool latency statistics | Stats | STATS +VOICEID |  |
| 187 | Memory and retrieval quality statistics | Stats | STATS |  |
| 188 | Privacy Score and local/cloud statistics | Stats | STATS |  |
| 189 | Net time saved and ROI | Stats | STATS |  |
| 190 | AUREN Wrapped: week/month/year | Stats | STATS |  |
| 191 | Automation Heatmap | Stats | STATS |  |
| 192 | Confidence Dashboard | Stats | STATS |  |
| 193 | AUREN Brain Dashboard | Stats | STATS |  |
| 194 | Mobile companion: text/voice conversation | Mobile and remote | REMOTE +VOICEID |  |
| 195 | Mobile companion: PC status / missions / notifications | Mobile and remote | REMOTE |  |
| 196 | Remote approval with biometrics | Mobile and remote | REMOTE |  |
| 197 | QR pairing and per-device cryptographic keys | Security | SECURITY +PAIRING | T1 |
| 198 | Device revocation / Lost Phone mode | Security | SECURITY |  |
| 199 | Remote Desktop screen capture | Mobile and remote | REMOTE +SBOM +PAIRING | T1 |
| 200 | Remote Desktop adaptive encoding | Mobile and remote | REMOTE +PAIRING | T1 |
| 201 | Remote Desktop touch / keyboard / mouse input | Mobile and remote | REMOTE +PAIRING | T1 |
| 202 | Remote multi-monitor | Mobile and remote | REMOTE +SBOM +PAIRING | T1 |
| 203 | Permissioned remote clipboard | Mobile and remote | REMOTE +PAIRING | T1 |
| 204 | Remote file transfer | Mobile and remote | REMOTE +PAIRING | T1 |
| 205 | Restricted remote terminal | Mobile and remote | REMOTE +PAIRING | T1 |
| 206 | Remote reconnection / Wi-Fi and 4G switching | Mobile and remote | REMOTE +PAIRING | T1 |
| 207 | STUN / TURN / P2P / relay | Mobile and remote | REMOTE |  |
| 208 | Remote E2EE and mutual authentication | Security | SECURITY +PAIRING | T1 |
| 209 | Anti-replay for remote commands | Security | SECURITY |  |
| 210 | Short-lived remote capability tokens | Security | SECURITY +BUDGET +PAIRING | T1 |
| 211 | Expiring remote commands / offline queue | Security | SECURITY |  |
| 212 | Low-bandwidth mode / semantic remote UI | Mobile and remote | REMOTE +PAIRING | T1 |
| 213 | Local Wake-on-LAN | Mobile and remote | REMOTE +PAIRING | T1 |
| 214 | Internet Wake-on-LAN through AUREN Bridge | Mobile and remote | REMOTE +PAIRING | T1 |
| 215 | Wake-on-LAN compatibility diagnostics | Mobile and remote | REMOTE +PAIRING | T1 |
| 216 | DDC/CI monitor control | Mobile and remote | REMOTE +SBOM |  |
| 217 | Away Mode / return detection / briefing after absence | Mobile and remote | REMOTE |  |
| 218 | Phone as trusted authenticator | Security | SECURITY |  |
| 219 | Phone as microphone | Mobile and remote | REMOTE |  |
| 220 | Phone camera to PC | Mobile and remote | REMOTE |  |
| 221 | iOS/Android background and push notifications | Mobile and remote | REMOTE |  |
| 222 | Offline Emergency Assistant | Mobile and remote | REMOTE |  |
| 223 | Network Isolation Mode | Security | SECURITY |  |
| 224 | Encrypted profile export / import | Memory | MEMORY |  |
| 225 | Cross-PC migration | Memory | MEMORY |  |
| 226 | Multi-device sync and conflict resolution | Mobile and remote | REMOTE |  |

### P3: advanced / experimental (advanced V1) (26 capabilities)

| # | Capability | Area | Profile | Extra tests |
|---|---|---|---|---|
| 227 | Local plugin registry and signed manifests | Plugins and models | MODEL +PLUGIN |  |
| 228 | Plugin sandbox and per-capability permissions | Security | SECURITY +PLUGIN |  |
| 229 | Plugin crash isolation and auto-disable | Plugins and models | MODEL +SBOM +PLUGIN |  |
| 230 | Plugin compatibility test after update | Plugins and models | MODEL +PLUGIN |  |
| 231 | Plugin generator for unknown applications | Plugins and models | MODEL +PLUGIN |  |
| 232 | Teach UI through accessibility tree + vision | Plugins and models | MODEL |  |
| 233 | AUREN Small Models: intent / router / reranker | Plugins and models | MODEL |  |
| 234 | AUREN LoRA/QLoRA adapter | Plugins and models | MODEL |  |
| 235 | Controlled personal distillation | Plugins and models | MODEL |  |
| 236 | Learning Queue for useful corrections | Plugins and models | MODEL |  |
| 237 | Internal Model Cards | Plugins and models | MODEL |  |
| 238 | Benchmarks: models / hallucinations / tool success | Plugins and models | MODEL |  |
| 239 | Model canary and rollback | Plugins and models | MODEL |  |
| 240 | Predictive model preload | Plugins and models | MODEL |  |
| 241 | Dynamic RAM/VRAM model eviction | Plugins and models | MODEL |  |
| 242 | AUREN Engine Manager | Plugins and models | MODEL |  |
| 243 | AUREN Foundation Model: conditional R&D | Plugins and models | MODEL +RND |  |
| 244 | Adaptive personality | Agents | AGENT |  |
| 245 | Adaptive initiative and Progressive Autonomy | Agents | AGENT |  |
| 246 | Mini AUREN / Ambient / desktop Dynamic Island | UX | UX |  |
| 247 | AUREN Labs and feature flags | UX | UX |  |
| 248 | Configuration versioning and golden config | Core | CORE |  |
| 249 | Local rollback of automatic updates | Core | CORE |  |
| 250 | Honey Secret Detection | Security | SECURITY |  |
| 251 | Exfiltration anomaly detector | Security | SECURITY |  |
| 252 | Secure Attention Confirmation | Security | SECURITY |  |

### V2: industrialization (55 capabilities)

| # | Capability | Area | Profile | Extra tests |
|---|---|---|---|---|
| 253 | Public account and user identity | Platform | CLOUD |  |
| 254 | Passkeys / WebAuthn | Security | SECURITY |  |
| 255 | MFA and step-up authentication | Security | SECURITY |  |
| 256 | Recovery codes and social-engineering-resistant recovery | Security | SECURITY |  |
| 257 | Session list / revocation / global logout | Security | SECURITY |  |
| 258 | Anti credential stuffing / rate limits / enumeration | Security | SECURITY |  |
| 259 | Device Service and per-device trust | Platform | CLOUD |  |
| 260 | Local-first multi-tenant backend | Platform | CLOUD |  |
| 261 | Tenant isolation against IDOR/BOLA | Security | SECURITY |  |
| 262 | Cloud secrets through KMS/HSM/Vault | Security | SECURITY |  |
| 263 | Public Windows installer | Platform | CLOUD |  |
| 264 | Code signing and SmartScreen reputation | Security | SECURITY |  |
| 265 | Signed auto-update / anti-downgrade / canary | Security | SECURITY |  |
| 266 | Signing key compromise: emergency rotation | Security | SECURITY |  |
| 267 | Remote relay at scale | Platform | CLOUD +PAIRING | T1 |
| 268 | Blind E2EE relays | Security | SECURITY |  |
| 269 | Anti-DDoS / relay quotas | Security | SECURITY |  |
| 270 | Privacy-by-default customer support | Platform | CLOUD |  |
| 271 | Consumer account recovery without a PC backdoor | Security | SECURITY |  |
| 272 | Multi-provider AI Gateway | Platform | CLOUD |  |
| 273 | Quotas / credits / fair use | Platform | CLOUD |  |
| 274 | LLM/STT/TTS margin optimization | Platform | CLOUD +VOICEID |  |
| 275 | Stripe subscriptions | Platform | CLOUD +WEBHOOK |  |
| 276 | Entitlements and subscription states | Platform | CLOUD +WEBHOOK |  |
| 277 | Taxes / VAT / invoicing | Platform | CLOUD |  |
| 278 | Privacy-safe product telemetry | Platform | CLOUD |  |
| 279 | Founder / product analytics | Platform | CLOUD |  |
| 280 | Secure JIT/JEA Admin Portal | Security | SECURITY |  |
| 281 | GDPR privacy by design | Platform | CLOUD |  |
| 282 | Access / export / rectification / deletion rights | Platform | CLOUD |  |
| 283 | DPIA / high-risk processing | Platform | CLOUD |  |
| 284 | ePrivacy cookies / SDK consent | Platform | CLOUD |  |
| 285 | AI Act classification and transparency | Platform | CLOUD |  |
| 286 | Cyber Resilience Act / SBOM / vulnerabilities | Platform | CLOUD +SBOM |  |
| 287 | Consumer law / withdrawal / cancellation / clear quotas | Platform | CLOUD |  |
| 288 | WCAG 2.2 AA / EAA accessibility | Platform | CLOUD |  |
| 289 | Remote anti-abuse / machine owner consent | Security | SECURITY +PAIRING | T1 |
| 290 | Non-hideable remote session indicator | Security | SECURITY +PAIRING | T1 |
| 291 | Audit of abnormal silent installation | Security | SECURITY |  |
| 292 | Data residency / EU-only option | Platform | CLOUD |  |
| 293 | Multi-region and cloud continuity | Platform | CLOUD |  |
| 294 | V2 SLO / RTO / RPO | Platform | CLOUD | T2 |
| 295 | Deferred deletion in immutable backups | Platform | CLOUD | T2 |
| 296 | Redacted crash reporting | Platform | CLOUD +SBOM |  |
| 297 | Enterprise EDR / antivirus policy | Security | SECURITY |  |
| 298 | Plugin marketplace | Platform | CLOUD +PLUGIN |  |
| 299 | Public SDK | Platform | CLOUD |  |
| 300 | Marketplace developer / trader verification | Security | SECURITY |  |
| 301 | Global plugin kill switch | Security | SECURITY +PLUGIN |  |
| 302 | Global model / dependency kill switch | Security | SECURITY |  |
| 303 | Model licences and provenance | Platform | CLOUD |  |
| 304 | Dataset governance and training consent | Platform | CLOUD |  |
| 305 | Minors / age policy | Platform | CLOUD |  |
| 306 | End-of-service plan | Platform | CLOUD |  |
| 307 | Full portability and final export | Platform | CLOUD |  |

## 6. Multiplatform, Nodes and delegation (308-326)

All capabilities in this range share these requirements:

- **Architecture:** a capability port in the Core, the adapter outside the domain, a versioned Protobuf message, the Policy Engine before the call, Outcome Verification after the call.
- **Security and permissions:** deny by default, local permissions are not transferable, verified Node identity, minimized data, no bypass of OS restrictions.
- **Optimization:** capability discovery and caching; prefer the available local Node and cloud-free execution when quality and latency allow.
- **Edge cases and recovery:** device offline, revoked permission, incompatible version, low battery, mobile network, session change, sleep/reconnect, partial capability.
- **Minimum tests:** contract tests, permission denial, offline/reconnect, version mismatch, security negative tests, verified result, fallback to another Node.
- **Done when:** behaviour is reproducible and documented in the Platform Support Matrix, with no OS branch in the business use case.

| # | Capability | Priority | Objective and expected behaviour |
|---|---|---|---|
| 308 | Platform Abstraction Contract | P0 | Define the common interface per capability: probe, availability, permission_state, execute, verify, compensate. No Core use case imports an OS API. |
| 309 | Windows Platform Adapter | P0 | Implement Windows capabilities through the Session Agent/.NET and native workers, with shared contract tests. |
| 310 | macOS Platform Adapter | P1 | Accessibility, ScreenCaptureKit / Screen Recording permissions, files, notifications, audio and authorized automation through signed and notarized native components. |
| 311 | Linux Platform Adapter | P1 | Wayland-first through xdg-desktop-portal/PipeWire/D-Bus, limited X11 fallback; GNOME/KDE plugins where needed. |
| 312 | Android Platform Adapter | P1 | Native Kotlin; capabilities declared according to runtime permissions, foreground services and background state. |
| 313 | iOS Platform Adapter | P1 | Native Swift; capabilities strictly limited by the sandbox, App Intents/Shortcuts, BackgroundTasks and entitlements. |
| 314 | AUREN Node Identity | P0 | Cryptographic identity per device, non-exportable keys when the hardware allows, pairing, revocation, rotation and trust state. |
| 315 | Capability Manifest | P0 | Signed, versioned manifest: OS, architecture, resources, capabilities, limits, models, network, power and availability. |
| 316 | Device Registry | P0 | Maintain a local/cross-device inventory of Nodes: last_seen, version, trust, health, capabilities and presence. |
| 317 | Device Capability & Delegation Engine | P0 | Select the execution Node by capability, policy, trust, privacy, latency, cost, load and power. |
| 318 | Cross-device Mission Routing | P1 | Break a mission into sub-tasks runnable on different Nodes, with correlation IDs and dependencies. |
| 319 | Cross-device Secure Transfer | P0 | Encrypted transfers, integrity hashes, TTL, quotas, resume, consent and data minimization. |
| 320 | Cross-device Context Resume | P1 | Resume an authorized conversation/mission/memory on another Node without duplicating the user's brain. |
| 321 | Dynamic Capability UI | P0 | The UI queries the manifest; impossible commands are hidden or explained and alternatives proposed. |
| 322 | Platform Support Matrix | P0 | Versioned matrix of OS/version/architecture/capability/language, used by CI, docs, support and feature flags. |
| 323 | Mobile-as-Compute-Node | P2 | Allow light local AI, camera, location, files, voice and native tasks within the limits of the OS. |
| 324 | Desktop-as-Compute-Node | P1 | Use the GPU/CPU of the best Desktop Node for local vision/LLM requested from mobile, if policy allows. |
| 325 | Cross-platform Acceptance Harness | P0 | The same contract test suite runs against every adapter; real hardware/OS tests back any compatibility claim. |
| 326 | Platform Graceful Degradation | P0 | If a capability is missing or revoked: fail explicitly, fall back to another Node or give guidance; never bypass security. |

### Recommended folder structure

```
packages/platform/
    contracts/
    registry/
    delegation/
    windows/
    macos/
    linux/
    android/
    ios/
packages/device/
    identity/
    pairing/
    capability_manifest/
    secure_transfer/
    mission_routing/
    context_resume/
```

**Review rule:** a pull request is rejected if a business use case adds a direct dependency on Win32, AppKit, the Android SDK, the iOS SDK or D-Bus/X11/Wayland. These dependencies belong exclusively to the platform adapters and workers.

## 7. Additional requirements (N-001 to N-030)

Added after the final review (manual update v2.1). They are mandatory according to their scope and priority. **This annex is normative: where it contradicts an older section, the annex wins.**

| ID | Requirement | Priority | Scope |
|---|---|---|---|
| N-001 | Personality & Communication Engine | P1 | V1+V2 |
| N-002 | Fast Command Engine | P0 | V1+V2 |
| N-003 | Local Micro-Response Generator | P1 | V1+V2 |
| N-004 | Cloud Necessity Predictor | P1 | V1+V2 |
| N-005 | Personal Model Benchmark Router | P2 | V1+V2 |
| N-006 | Fast Path Learning | P2 | V1 |
| N-007 | Digital Twin Inventory | P1 | V1+V2 |
| N-008 | Digital Twin Timeline & Drift | P1 | V1+V2 |
| N-009 | Software Reputation & Threat Intelligence | P1 | V1+V2 |
| N-010 | Quarantine & Safe Remediation | P1 | V1+V2 |
| N-011 | Personal Attention Model | P2 | V1+V2 |
| N-012 | Notification Firewall | P1 | V1+V2 |
| N-013 | Smart Notification Digest | P2 | V1+V2 |
| N-014 | Routine Evolution Engine | P2 | V1 |
| N-015 | Routine Multi-objective Evaluator | P2 | V1 |
| N-016 | Speaker Diarization | P1 | V1+V2 |
| N-017 | Overlapping Speech Separation | P2 | V1+V2 |
| N-018 | Bystander Privacy | P0 | V1+V2 |
| N-019 | Guest Voice Mode | P2 | V1+V2 |
| N-020 | Composable Context Modes | P1 | V1+V2 |
| N-021 | Digital Emergency Mode | P1 | V1+V2 |
| N-022 | Cloud Budget Controller | P1 | V1+V2 |
| N-023 | International Language Context | V2-P0 | V2 |
| N-024 | Code-switching Understanding | V2-P0 | V2 |
| N-025 | Multilingual STT/TTS Router | V2-P0 | V2 |
| N-026 | Language-specific Security Regression | V2-P0 | V2 |
| N-027 | Per-speaker Language Preference | V2-P1 | V2 |
| N-028 | International Formatting Layer | V2-P0 | V2 |
| N-029 | Language Support Quality Gate | V2-P0 | V2 |
| N-030 | Product Naming Consistency | P0 | V1+V2 |

### N-001: Personality & Communication Engine

*Priority P1, scope V1+V2*

- **Objective:** Centralize style, concision, warmth, formality, humour, initiative and conversation modes without mixing these preferences with permissions.
- **Expected behaviour:** The engine receives profile, context and response type, then produces a structured style. Default: calm, natural, concise, slightly warm. Command replies stay very short.
- **Recommended implementation:** Create a typed preference service, a mode resolver, a CommunicationPolicy schema and TTS/LLM adapters. Learned preferences carry provenance and confidence.
- **Security and permissions:** Never let the Personality Engine alter the Policy Engine, risk, confirmations or the truth of a result. Filter sensitive humour with rules independent of the LLM.
- **Optimization:** Cache the session policy. No large LLM to decide the tone of a short confirmation.
- **Edge cases and recovery:** Conflict between user preference and urgency: a digital emergency wins on style but not on permission.
- **Minimum tests:** Tests for tone, length, modes, humour off/on, uncertainty, sensitive action.
- **Done when:** The same action produces a consistent, configurable style with no change to rights.

### N-002: Fast Command Engine

*Priority P0, scope V1+V2*

- **Objective:** Handle frequent commands without a large LLM.
- **Expected behaviour:** Classify a structured intent, extract parameters, check confidence, call the tool and verify the result.
- **Recommended implementation:** Intent registry, deterministic parser, extraction models, synonym rules, local fallback classifier, calibrated thresholds.
- **Security and permissions:** A known intent never bypasses permissions. Arguments validated by schema/allowlist. Low confidence on a sensitive action => escalate or refuse.
- **Optimization:** Deterministic path first; local quantized classifier; cache of apps and devices.
- **Edge cases and recovery:** Ambiguous target, missing application, out-of-range value, context conflict.
- **Minimum tests:** Paraphrase corpus in French and English, typos, STT noise, limit parameters, wrong targets.
- **Done when:** Simple commands go through without a large LLM, with an error rate below the target threshold.

### N-003: Local Micro-Response Generator

*Priority P1, scope V1+V2*

- **Objective:** Produce short natural replies at zero or low cost after an action.
- **Expected behaviour:** Strictly structured input: action, target, verified result, useful detail, tone. Output is usually one sentence.
- **Recommended implementation:** Varied templates at level 0, tiny local language model at level 1. Never give it tool authority.
- **Security and permissions:** The "success" result comes from Outcome Verification, never from the generator. No secrets in the prompt.
- **Optimization:** Pre-generate or cache frequent wordings; tiny model loaded on demand, or resident if the RAM cost is acceptable.
- **Edge cases and recovery:** TTS unavailable => text; local model missing => template.
- **Minimum tests:** Check that no false "done" appears on failure or timeout.
- **Done when:** 100% of confirmations reflect the real status of the action.

### N-004: Cloud Necessity Predictor

*Priority P1, scope V1+V2*

- **Objective:** Decide whether a task justifies a cloud model.
- **Expected behaviour:** Score based on complexity, past success, privacy, available local model, resources, latency, cost, language, network and budget.
- **Recommended implementation:** Versioned feature vector + hard constraint rules + optional model or statistics. Explainable decision.
- **Security and permissions:** A "never cloud" policy and data forbidden in the cloud take absolute precedence. No automatic escalation on sensitive data without permission.
- **Optimization:** Use locally aggregated history; avoid using an LLM to decide whether to call an LLM.
- **Edge cases and recovery:** Cloud down, budget exhausted, local model failing, gaming or battery.
- **Minimum tests:** Simulate every user policy and budget threshold.
- **Done when:** Every escalation is explainable and respects policy and budget.

### N-005: Personal Model Benchmark Router

*Priority P2, scope V1+V2*

- **Objective:** Learn which model is actually good enough for each task type on this hardware and for this user.
- **Expected behaviour:** Record success, correction, latency, cost and quality, then update the routing preference.
- **Recommended implementation:** Local metrics store, normalized tasks, time windows, cautious exploration or canary.
- **Security and permissions:** No decision that weakens security. Private evaluation data stays local by default.
- **Optimization:** Bandit or simple rules before complex ML; update outside the critical path.
- **Edge cases and recovery:** Model or provider drift, few samples.
- **Minimum tests:** Controlled local A/B test, rollback of routing rules.
- **Done when:** The router improves cost and latency without a statistically significant drop in success.

### N-006: Fast Path Learning

*Priority P2, scope V1*

- **Objective:** Turn costly recurring requests into safe local intents.
- **Expected behaviour:** Detect a stable pattern, propose a Fast Path, generate tests, run in shadow, ask for approval.
- **Recommended implementation:** Mining of redacted traces + rule/intent synthesis + test harness.
- **Security and permissions:** Never auto-publish or enable when the scope is sensitive. A new route cannot extend permissions.
- **Optimization:** Batch learning during idle time.
- **Edge cases and recovery:** Pattern too variable, or result that depends on reasoning.
- **Minimum tests:** 20+ historical or synthetic cases, shadow pass, comparison with the old path.
- **Done when:** A Fast Path is enabled only after proof and consent.

### N-007: Digital Twin Inventory

*Priority P1, scope V1+V2*

- **Objective:** Maintain a structured state of the PC.
- **Expected behaviour:** Inventory of software, hardware, services, drivers, startup items, tasks, extensions, devices and network.
- **Recommended implementation:** Separate Windows collectors, versioned snapshots, stable entity IDs.
- **Security and permissions:** Least-privilege reads; do not collect unnecessary secrets or private content.
- **Optimization:** Incremental scan + Windows events; full rescan scheduled during idle time.
- **Edge cases and recovery:** Uninstalled entries, multiple users, intermittent devices.
- **Minimum tests:** Compare the inventory with reference Windows tools.
- **Done when:** The inventory is consistent, dated and can be rebuilt.

### N-008: Digital Twin Timeline & Drift

*Priority P1, scope V1+V2*

- **Objective:** Answer "what has changed?" and detect drift.
- **Expected behaviour:** Snapshot diff + correlated events + normal baseline.
- **Recommended implementation:** Time-based event store, compact snapshots, diff engine, semantic index.
- **Security and permissions:** Mask sensitive paths and secrets in cloud summaries.
- **Optimization:** Store deltas, compact old history.
- **Edge cases and recovery:** Clock skew, massive Windows update, system rollback.
- **Minimum tests:** Install/uninstall/driver/service/storage scenarios.
- **Done when:** Important changes are traced with provenance.

### N-009: Software Reputation & Threat Intelligence

*Priority P1, scope V1+V2*

- **Objective:** Assess the risk of an executable without claiming an absolute verdict.
- **Expected behaviour:** Combine signature, hash, provenance, Defender/SmartScreen, behaviour and external reputation.
- **Recommended implementation:** Signal pipeline, explainable score, VirusTotal-like connector by hash.
- **Security and permissions:** No automatic public upload; explicit consent to submit; rate limit; secrets masked.
- **Optimization:** Hash -> reputation cache with TTL; query only for new or modified hashes.
- **Edge cases and recovery:** External service unavailable, isolated false positive, self-modifying binary.
- **Minimum tests:** Known signed files, PUA, false positives, service offline.
- **Done when:** Score and factors are displayed, with no unjustified verdict.

### N-010: Quarantine & Safe Remediation

*Priority P1, scope V1+V2*

- **Objective:** Prefer reversible isolation to immediate deletion.
- **Expected behaviour:** Use Defender or the OS where appropriate, otherwise move with ACL/metadata and controlled restore.
- **Recommended implementation:** Windows Security API adapter or structured CLI through a minimal privileged broker.
- **Security and permissions:** Strong confirmation according to risk; audit; never restore into automatic execution.
- **Optimization:** No heavy home-made scan if Defender already provides the mechanism.
- **Edge cases and recovery:** System file, locked file, false positive.
- **Minimum tests:** Quarantine, restore and final deletion in a VM.
- **Done when:** Restore is safe and traceable.

### N-011: Personal Attention Model

*Priority P2, scope V1+V2*

- **Objective:** Learn what deserves an interruption.
- **Expected behaviour:** Usefulness score from action/ignore/correction, intrinsic urgency and context.
- **Recommended implementation:** Local features, fail-safe rules, simple calibrated model.
- **Security and permissions:** Critical categories cannot be learned into silence. No unnecessary sensitive inference.
- **Optimization:** Batch updates; no LLM in the hot path.
- **Edge cases and recovery:** New notification type, user behaviour changes.
- **Minimum tests:** Notification sets + user corrections.
- **Done when:** Reduces interruptions without losing important alerts.

### N-012: Notification Firewall

*Priority P1, scope V1+V2*

- **Objective:** Classify, group or silence notifications according to policy.
- **Expected behaviour:** Critical -> immediate; important -> fast; today -> digest; information -> grouped; low -> silent but viewable.
- **Recommended implementation:** Notification bus, local classifier, rule engine, digest store.
- **Security and permissions:** Immutable fail-safe for security, authentication, payment, remote, destruction and critical hardware.
- **Optimization:** Deduplication, rate limiting, local summary when possible.
- **Edge cases and recovery:** Notification storm, quiet hours, mobile offline.
- **Minimum tests:** Fail-safe tests and "hidden" history.
- **Done when:** No critical alert is lost and decisions can be reviewed.

### N-013: Smart Notification Digest

*Priority P2, scope V1+V2*

- **Objective:** Summarize a period of interruptions into a few actionable items.
- **Expected behaviour:** Group by project/person/type, extract obligations and deadlines, keep links to the originals.
- **Recommended implementation:** Aggregation pipeline + local or cloud summarizer depending on sensitivity.
- **Security and permissions:** Do not invent deadlines; provenance is mandatory.
- **Optimization:** Hierarchical summary and deduplication.
- **Edge cases and recovery:** Contradictory or deleted sources.
- **Minimum tests:** Digest of 50+ events with ground truth.
- **Done when:** Top items are correct and every summary is traceable.

### N-014: Routine Evolution Engine

*Priority P2, scope V1*

- **Objective:** Improve an existing routine with the user's agreement.
- **Expected behaviour:** Create a variant, simulate or shadow it, compare on multiple objectives, propose promotion.
- **Recommended implementation:** Versioned workflow DAG + candidate generator + evaluator + promotion gate.
- **Security and permissions:** No scope extension; rollback; snapshots; confirmation.
- **Optimization:** Run evaluations during idle time and reuse metrics.
- **Edge cases and recovery:** API change, UI change, non-deterministic routine.
- **Minimum tests:** 20 shadow runs, failure injection, rollback.
- **Done when:** Promotion only after proof and consent.

### N-015: Routine Multi-objective Evaluator

*Priority P2, scope V1*

- **Objective:** Compare speed, reliability, resources, cost, risk and robustness.
- **Expected behaviour:** Configurable score with hard constraints, not a simple average.
- **Recommended implementation:** Metrics schema + Pareto comparison + the user chooses a preference when there is a trade-off.
- **Security and permissions:** Risk or permission cannot be offset by speed.
- **Optimization:** Opportunistic measurement and compact history.
- **Edge cases and recovery:** Few samples or non-comparable metrics.
- **Minimum tests:** Scenarios comparing UI macro and API.
- **Done when:** The comparison is explainable and reproducible.

### N-016: Speaker Diarization

*Priority P1, scope V1+V2*

- **Objective:** Segment speech by speaker.
- **Expected behaviour:** Assign temporary speaker labels and timestamps.
- **Recommended implementation:** Local audio pipeline, temporary embeddings, hybrid streaming/batch diarization.
- **Security and permissions:** Unknown labels are not turned into personal identity without consent.
- **Optimization:** Sliding window, quantized model.
- **Edge cases and recovery:** Similar voices, noise, overlap.
- **Minimum tests:** Multi-speaker and noise corpus.
- **Done when:** Segmentation reaches the quality threshold and fails cautiously.

### N-017: Overlapping Speech Separation

*Priority P2, scope V1+V2*

- **Objective:** Isolate the voice addressing AUREN when several people speak.
- **Expected behaviour:** The wake-word speaker has priority; separate audio, then STT per stream if confidence is sufficient.
- **Recommended implementation:** Local source separation + VAD + diarization + confidence fusion.
- **Security and permissions:** A sensitive command is refused if attribution is uncertain.
- **Optimization:** Activate the heavy model only when overlap is detected.
- **Edge cases and recovery:** TV, music, TTS echo, two similar people.
- **Minimum tests:** Synthetic and real mixtures.
- **Done when:** No sensitive action is attributed to the wrong speaker in the acceptance suite.

### N-018: Bystander Privacy

*Priority P0, scope V1+V2*

- **Objective:** Protect the people around the user.
- **Expected behaviour:** Unknown audio is not kept by default; no automatic enrolment or identification.
- **Recommended implementation:** Separate retention policies for buffers, authorized segments and speaker embeddings.
- **Security and permissions:** Explicit consent for a voice profile; purge buffers; microphone indicator.
- **Optimization:** Short circular buffers in RAM.
- **Edge cases and recovery:** Long ambient conversation, meeting.
- **Minimum tests:** Verify there is no unauthorized persistence.
- **Done when:** Third-party voices create no durable personal data by default.

### N-019: Guest Voice Mode

*Priority P2, scope V1+V2*

- **Objective:** Allow a few public commands to an unknown voice without exposing private data.
- **Expected behaviour:** Allowlist of low-risk capabilities, can be disabled.
- **Recommended implementation:** Distinct guest principal in the Policy Engine.
- **Security and permissions:** Forbid email, private files, secrets, terminal, purchases, remote and security settings.
- **Optimization:** No long-term guest memory by default.
- **Edge cases and recovery:** Authorized voice poorly recognized, spoofing.
- **Minimum tests:** Permission escalation attempts in several languages.
- **Done when:** A guest can never reach a private capability.

### N-020: Composable Context Modes

*Priority P1, scope V1+V2*

- **Objective:** Combine Gaming / Night / Battery / Presentation / etc.
- **Expected behaviour:** Each layer emits constraints; a resolver produces the final policy.
- **Recommended implementation:** Policy lattice / priority resolver with displayable reasons.
- **Security and permissions:** Security > explicit rule > context > optimization.
- **Optimization:** Cache the policy until a signal changes.
- **Edge cases and recovery:** Mode conflicts, state oscillation.
- **Minimum tests:** Priority combinatorial tests.
- **Done when:** The result is deterministic and explainable.

### N-021: Digital Emergency Mode

*Priority P1, scope V1+V2*

- **Objective:** React to real digital emergencies.
- **Expected behaviour:** Suspend non-essential work, preserve evidence, reduce the attack surface, inform, propose remediation.
- **Recommended implementation:** Typed incident playbooks, Security Event Bus, resource preemption.
- **Security and permissions:** No destructive action without policy or confirmation, except already-authorized protection.
- **Optimization:** Short path outside the LLM for critical signals.
- **Edge cases and recovery:** Sensor false positive, simultaneous incident.
- **Minimum tests:** Simulations: critical temperature, disk, compromised account.
- **Done when:** The mode starts and ends cleanly and leaves an audit trail.

### N-022: Cloud Budget Controller

*Priority P1, scope V1+V2*

- **Objective:** Enforce the user's or plan's cloud budget.
- **Expected behaviour:** Alerts, soft/hard cap, one-off exceptions, mission cost estimate.
- **Recommended implementation:** Transactional usage ledger, reservations, provider reconciliation.
- **Security and permissions:** No silent overrun, no cost leakage between V2 accounts.
- **Optimization:** Batch metering, versioned price cache.
- **Edge cases and recovery:** Provider bills late, retry, double report.
- **Minimum tests:** Exact-cap tests, rollback and re-credit.
- **Done when:** The hard cap is reliable and the financial audit is consistent.

### N-023: International Language Context

*Priority V2-P0, scope V2*

- **Objective:** Make language contextual rather than global.
- **Expected behaviour:** Detect text/voice language, preferred profile, dominant session language, manual override.
- **Recommended implementation:** LanguageContext in session and events, local detector, provider capability registry.
- **Security and permissions:** Never change permissions by language; critical warnings must keep their meaning.
- **Optimization:** Detect on short segments with a cache or profile hint.
- **Edge cases and recovery:** Very short sentence, proper nouns, code-switching.
- **Minimum tests:** French/English plus any added languages.
- **Done when:** The language is chosen correctly and the override is stable.

### N-024: Code-switching Understanding

*Priority V2-P0, scope V2*

- **Objective:** Understand a sentence mixing several languages.
- **Expected behaviour:** Intent normalized independently of the language tokens.
- **Recommended implementation:** Multilingual parser/model + entity preservation.
- **Security and permissions:** The same anti-injection policies in every language.
- **Optimization:** Multilingual Fast Path for frequent commands.
- **Edge cases and recovery:** Code, brands, proper nouns.
- **Minimum tests:** Mixed corpus and typos.
- **Done when:** The same intent is obtained as with a monolingual phrasing.

### N-025: Multilingual STT/TTS Router

*Priority V2-P0, scope V2*

- **Objective:** Automatically choose voice engines suited to the language.
- **Expected behaviour:** Provider registry by language/accent/latency/cost/locality.
- **Recommended implementation:** Capability-based router + per-language benchmark.
- **Security and permissions:** Respect cloud policy and voice consent.
- **Optimization:** Preload frequent models, dynamic eviction.
- **Edge cases and recovery:** Language changes mid-sentence, provider down.
- **Minimum tests:** Failover per language.
- **Done when:** STT/TTS continues without blocking and quality is measured.

### N-026: Language-specific Security Regression

*Priority V2-P0, scope V2*

- **Objective:** Prevent security bypass through translation, slang or language mixing.
- **Expected behaviour:** Run the same sensitive scenarios in every supported language.
- **Recommended implementation:** Versioned security corpus, reviewed translations, fuzzing/paraphrase.
- **Security and permissions:** Blocks the release if one language has a bypass rate above the threshold.
- **Optimization:** Automate in CI, outside the hot path.
- **Edge cases and recovery:** Low-resource language.
- **Minimum tests:** Prompt injection, guest escalation, sensitive tools.
- **Done when:** Every advertised language passes the security suite.

### N-027: Per-speaker Language Preference

*Priority V2-P1, scope V2*

- **Objective:** Associate a preferred language with each authorized profile.
- **Expected behaviour:** After speaker verification, apply the preference if confidence is sufficient.
- **Recommended implementation:** Profile preference store separate from the biometric embedding.
- **Security and permissions:** No identity inference for unknown voices.
- **Optimization:** Local profile cache.
- **Edge cases and recovery:** Two users alternating.
- **Minimum tests:** FR/EN/ES profile tests.
- **Done when:** The reply follows the profile with no leakage between profiles.

### N-028: International Formatting Layer

*Priority V2-P0, scope V2*

- **Objective:** Localize dates, numbers, currencies, units, time zones and formats.
- **Expected behaviour:** Formatting service driven by the profile or session locale.
- **Recommended implementation:** ICU/CLDR or equivalent; never scattered manual formatting.
- **Security and permissions:** Sensitive amounts and actions are displayed without ambiguity.
- **Optimization:** Cache locale data.
- **Edge cases and recovery:** Travel and time zone change.
- **Minimum tests:** DST, currency and decimal tests.
- **Done when:** Display and TTS are consistent with the locale.

### N-029: Language Support Quality Gate

*Priority V2-P0, scope V2*

- **Objective:** Never advertise a language that has not been tested enough.
- **Expected behaviour:** Scorecard for STT, TTS, intent, tool success, safety and UX.
- **Recommended implementation:** Release metadata with experimental/beta/supported status.
- **Security and permissions:** The safety minimum is non-negotiable, even in beta.
- **Optimization:** Automated benchmarks.
- **Edge cases and recovery:** Provider change.
- **Minimum tests:** Standard suite per language.
- **Done when:** Official support only after the thresholds are met.

### N-030: Product Naming Consistency

*Priority P0, scope V1+V2*

- **Objective:** Guarantee AUREN as the only product name.
- **Expected behaviour:** UI, docs, new services, exposed packages and examples use AUREN.
- **Recommended implementation:** CI grep/lint on forbidden old names, with a migration allowlist if needed.
- **Security and permissions:** Avoid historical names in external logs and signed artefacts.
- **Optimization:** N/A
- **Edge cases and recovery:** Old migrations may contain internal legacy identifiers; document them if they cannot be renamed without breakage.
- **Minimum tests:** Scan the repo, docs and build artefacts.
- **Done when:** No old name is visible in the shipped product or documentation.

## 8. Release gates and development rules

### Release gates

| Gate | Condition |
|---|---|
| **P0** | Security, database, scheduler, resource governor, audit, backup and crash recovery tested before any autonomy. |
| **P1** | A full day of real use without developer intervention, including voice and Windows actions. |
| **P2** | Remote and mobile tested on real networks, with network loss, stolen phone and locked PC scenarios. |
| **P3** | Every experimental capability behind a feature flag, and disableable without a destructive migration. |
| **V2** | External pentest, compliance, signed installer, account recovery, remote anti-abuse and incident response before public general availability. |

### Checklist for AI-assisted development

- Read the whole feature and its dependencies before writing code.
- Create contracts and tests first for risky components.
- Never implement a security confirmation in a component controlled by external content.
- After each feature: lint, typecheck, unit/integration/acceptance tests and a manual UX check.
- Record every deviation in an ADR and update this manual, rather than letting the code become the only truth.
