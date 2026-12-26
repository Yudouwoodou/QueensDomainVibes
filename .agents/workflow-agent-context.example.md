# Workflow Agent Context — QueensDomainVibes

> **This file is optional and human-curated** — skills read it if present, degrade gracefully if
> absent, and never edit it.
>
> **Division of labor:** put coding standards and stack details in `AGENTS.md` (root + per-area
> files). Use this file only for pipeline wiring: MCP server name, KG vocabulary, extra review
> gates, issue-tracker format, and companion skills.

---

## Memory Server

- **MCP server name:** `knowledge-graph`
- **Backing JSONL path:** `/absolute/path/to/QueensDomainVibes/.agents/knowledge_graph.jsonl` *(used by `/reviewer-auditor` window guard and `/memory-graph-curator`)*

## Global Memory Server

- **MCP server name:** `global-knowledge`
- **Backing JSONL path:** `/absolute/path/to/global/memory.jsonl` *(shared by every repo; used by `/reviewer-auditor` window guard and `/memory-graph-curator`)*
- **Holds:** knowledge that applies across mods and repos (UE4SS and Unreal Engine 4.27 behaviour, haptic modding best practices, CowTipper Mod API patterns). Queen's Domain–specific classes, hooks and decisions stay in the project graph.

---

## Vocabulary

### Entity Types

Preferred `entityType` values (PascalCase) for this repo's Knowledge Graph entries:

- `ArchitecturePattern` — structural or design decisions and module boundaries
- `BestPractice` — tactical choices with rationale
- `CodingStandard` — naming, formatting, and testing conventions
- `KnownBehavior` — verified game, Unreal or UE4SS quirks, or environment constraints
- `GameHook` — a verified hook point (full UFunction or asset path, parameters read, what it signals, and the runtime log evidence)
- `Workflow` — handoff and process conventions

### Domain Terms

Controlled vocabulary for KG queries (`search_nodes`) and entity names — use verbatim:

- `UE4SS` — The Unreal mod loader installed in the game's `Binaries\Win64\ue4ss` folder
- `CowTipperModApi` — CowTipper's local Mod API (`ws://127.0.0.1:7398/mod`; `hello` / `effect` / `levels` / `stop` messages)
- `ForceFeedbackEffect` — A named Unreal rumble asset; the game's player effects are in `Content/Player/ForceFeedback/`
- `Play World Rumble` — The function in the game's `/Game/Blueprints/RumbleFunctions` Blueprint that all rumble passes through, including `Play Player Rumble`; the hook point for `ForceFeedbackEffect` events. The game never uses the engine's `ClientPlayForceFeedback`
- `RumbleLogger` — The diagnostic step that records which `ForceFeedbackEffect` plays, when, and with which input device

---

## Extra Review Checks

Additional non-negotiable checks enforced verbatim by `/reviewer-auditor` and `/repo-curator`:

- [ ] Every new or changed vibration signal matches the signal matrix in the session's `_artifacts/PLAN.md` (source hook, CowTipper message type, default shape)
- [ ] Every hook cites its runtime evidence (a `UE4SS.log` or `RumbleLogger` line) in `_artifacts/DEV_LOG.md`

<!-- Code conventions belong in the root AGENTS.md, which the reviewer already enforces. Do not repeat them here. -->

---

## Issue Tracker *(optional — used by `/repo-curator`)*

<!-- Fill in once the repo has a tracker. -->

---

## Cross-Linked Skills *(optional — used by `/developer-executor`)*

<!-- Add companion skills here as needed. -->
