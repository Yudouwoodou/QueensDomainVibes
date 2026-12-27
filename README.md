# QueensDomainVibes

Vibration for *Queen's Domain* through **CowTipper**. Hits, damage, dashes, doors and other moments that have controller rumble in the game each get their own vibration. It works with a controller and with keyboard and mouse.

It has two parts:

- a small **UE4SS Lua mod**, which notes what happens in the game. It changes nothing in the game.
- a **companion program**, which you run beside the game. It decides what vibrates and talks to CowTipper.

## Requirements

- Windows, and *Queen's Domain* on Steam
- [UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) v4.0.0, installed in the game's `QueensDomain\Binaries\Win64` folder
- CowTipper, running on the same computer with its Mod API on
- The [.NET 10 SDK](https://dotnet.microsoft.com/download), to build the companion

## Install

1. Close the game.
2. In PowerShell, in this folder:

   ```powershell
   .\tools\Install.ps1
   dotnet build -c Release
   ```

   If the game is not in the default Steam folder, add `-GameDir "<path>"` to the first command.

## Use

Start the game, CowTipper and the companion, in any order:

```powershell
.\src\QueensDomainVibes\bin\Release\net10.0\QueensDomainVibes.exe
```

The companion's window shows whether CowTipper is connected, what the game is doing, and whether vibration is on. It waits for whatever is missing and reconnects by itself.

- **F9** mutes and unmutes, whichever window has focus. The game still receives the key.
- Close the window or press Ctrl+C to exit.

## Settings

The first start creates `QueensDomainVibes.config.json` beside the program. Changes apply as soon as you save the file. If a change is not valid, the window says why and the previous settings stay in use.

| Setting | Default | Meaning |
|---|---|---|
| `port` | 7398 | CowTipper's Mod API port. A change applies at the next connection |
| `masterScale` | 1 | Multiplies every strength, from 0 to 5 |
| `worldFullStrengthDistance` | 300 | Rumble away from the player is at full strength up to this distance (Unreal units, about 1 cm each) |
| `worldSilentDistance` | 1500 | From this distance on, it is not felt |
| `logSignals` | true | Show each effect in the window |
| `signals` | see below | Settings for each signal |

Each signal has:

- `enabled`: `true` or `false`
- `strength`: 0 to 100, before CowTipper's own limits
- `seconds`: 0.1 to 60
- `pattern`: `steady`, `earthquake`, `fireworks`, `wave` or `pulse`
- `cooldownMs`: shortest time between two of these effects

| Signal | Plays for | Strength | Seconds | Cooldown (ms) |
|---|---|---|---|---|
| `swing` | Swinging a weapon (off by default) | 15 | 0.15 | 150 |
| `heavySwing` | Heavy swing (off by default) | 25 | 0.25 | 200 |
| `throwOrShoot` | Throwing or shooting | 25 | 0.15 | 100 |
| `hitScenery` | Hitting scenery | 25 | 0.15 | 150 |
| `hitImmune` | Hitting an immune enemy | 20 | 0.15 | 100 |
| `hitResisted` | Resisted hit | 30 | 0.2 | 100 |
| `hitNormal` | Normal hit | 45 | 0.25 | 100 |
| `hitWeakness` | Hitting a weakness | 65 | 0.35 | 100 |
| `ultraMove` | Ultra move | 80 | 0.8 | 500 |
| `tookDamage` | Taking damage | 65 | 0.5 | 200 |
| `tookBigDamage` | Taking big damage | 90 | 0.9 | 300 |
| `damageTick` | Poison and magic fire | 30 | 0.25 | 300 |
| `fellInPit` | Falling into a pit | 80 | 0.8 | 1000 |
| `died` | Dying | 100 | 2 | 3000 |
| `lowHealthBeat` | Low-health heartbeat | 25 | 0.2 | 400 |
| `dash` | Dashing | 25 | 0.2 | 150 |
| `landing` | Landing (off by default) | 15 | 0.12 | 200 |
| `drinkPotion` | Drinking a potion (`wave`) | 25 | 0.5 | 500 |
| `smallBump` | Small bumps, keys and levers | 25 | 0.2 | 200 |
| `bigImpact` | Big impacts | 60 | 0.45 | 200 |
| `hugeImpact` | Huge impacts | 85 | 0.7 | 300 |
| `loop` | Continuous rumble, such as elevators | 25 | until it ends | none |
| `fallback` | Any other rumble | 25 | 0.2 | 200 |

When several effects come within 80 ms, a later one plays only if it is stronger. Saving the settings ends any continuous rumble that is playing.

### Command line

| Option | Meaning |
|---|---|
| `--config <path>` | Use another settings file |
| `--events <path>` | Read another event file |
| `--no-hotkey` | Do not use F9 |

## Problems

- **"Game: not running" while you play:** look for `[QueensDomainVibes]` in `ue4ss\UE4SS.log` in the game's `Win64` folder. If it is not there, install the mod again.
- **"CowTipper: not connected":** check that CowTipper is running and that `port` matches its `modPort`.
- **Everything is connected but nothing vibrates:** check that the window does not say `MUTED`, and that CowTipper is not paused and shows a toy.

## Uninstall

Close the game and the companion, run `.\tools\Install.ps1 -Uninstall`, and delete this folder. You can also delete `%TEMP%\QueensDomainVibes-events.tsv`.

## Event file contract

For developers. The Lua mod empties `%TEMP%\QueensDomainVibes-events.tsv` when the game starts, then adds one UTF-8 line per event. Fields are separated by tabs: format version (`1`), sequence number, event type, then the fields below. Numbers use a decimal point. The companion skips lines it does not understand.

| Type | Fields | Sent when |
|---|---|---|
| `session` | mod version | The mod loads |
| `alive` | paused (0/1), player present (0/1) | Every 250 ms |
| `rumble` | effect name, intensity multiplier, looping (0/1), `player` or `world`, distance to the player (999999 if unknown), loop id (0 if it cannot be tracked) | The game asks for rumble |
| `loop_end` | loop id | A tracked loop ends |
| `low_health_beat` | none | The low-health heartbeat plays |
| `died`, `respawned` | none | The player dies or respawns |
