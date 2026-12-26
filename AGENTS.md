# AGENTS.md — QueensDomainVibes

A UE4SS mod for *Queen's Domain* that turns the game's rumble effects and gameplay events into vibration commands, and sends them to **CowTipper** over its local Mod API. It should work the same for keyboard-and-mouse and controller players.

## Stack

- **Game:** *Queen's Domain* (Steam app 1799840), Unreal Engine 4.27, x64, Shipping build. `<GameDir>` is `C:\Program Files (x86)\Steam\steamapps\common\QueensDomain`
- **Loader:** UE4SS v4.0.0 (`30afe5ff`), started by `dwmapi.dll` in `<GameDir>\QueensDomain\Binaries\Win64\`. It detects engine version 4.27 without an override
- **Output:** CowTipper Mod API at `ws://127.0.0.1:<modPort>/mod` (default port `7398`). The protocol contract is `C:\Users\smuga\Code\CowTipper\MOD_API.md`
- **Mod language, toolchain and tests:** not decided. The first `_artifacts/PLAN.md` chooses them; record the choice here. UE4SS Lua has no built-in networking, so a Lua-only mod cannot reach CowTipper by itself

## Install & logs

- Mods go in `<GameDir>\QueensDomain\Binaries\Win64\ue4ss\Mods\<ModName>\`
- The runtime log is `<GameDir>\QueensDomain\Binaries\Win64\ue4ss\UE4SS.log`. Each launch replaces it, so copy any evidence worth keeping into `_artifacts/`

## Code Conventions

### Hooks
- Hook functions by their Unreal path or name, not by a hard-coded address, so that a game update does not silently break them.
- Confirm that a hook fires in the running game before building a signal on it. An asset or function name found in the game files is only a candidate.
- Hooks only observe. Never change arguments, return values, gameplay, saves or game files.
- Never block the game thread: no network calls or waiting inside a hook.
- Check that Unreal objects are valid before reading them. They can be destroyed between frames and on level load.
- Limit signals to the local player. Do not vibrate for events that only concern enemies or other actors.

### Signals and output
- Every vibration goes through CowTipper. Never reference Intiface, Buttplug or a device library.
- Keep signal logic (strengths, cooldowns, priorities) separate from hooks and from transport, so that it can be tested without the game.
- Clamp outgoing values to the ranges in `MOD_API.md` in one place, where messages are built.
- A continuous signal must stop on death, pause, level load and exit. Never leave a stream refreshing after its cause has ended.
- New signals must be approved in `_artifacts/PLAN.md` before implementation.

## Repository hygiene

- Never commit game binaries, extracted game assets, UE4SS binaries, build output or runtime logs.
- `_artifacts/`, `.mcp.json`, `.agents/mcp_config.json` and `.agents/workflow-agent-context.md` are local working state and stay uncommitted.

## Agent pipeline

This repository uses the `/architect-planner` → `/developer-executor` → `/reviewer-auditor` pipeline configured in `.agents/workflow-agent-context.md`:
- Project Knowledge Graph: `knowledge-graph` (`.agents/knowledge_graph.jsonl`)
- Cross-repository Knowledge Graph: `global-knowledge`
