# Airport Architect

A public, AI-created airport building and management game in Godot 4.8 with C#. Read `docs/design.md` for what it should be, `docs/architecture.md` for how it works and `docs/roadmap.md` for what comes next.

## Rules
- Gameplay comes before graphics.
- Every problem in the airport must explain itself in plain words. An open box must never be the best terminal.
- `sim/` never references Godot. The simulation stays deterministic: same layout, plan and seed, same day.
- Design for many processor cores and big crowds from the start.
- Numbers live in `sim/Tuning.cs`. Say whether a number is researched or a guess.
- This repository is public. Never commit personal details, computer names, local paths or keys. Write documents for a reader who knows nothing about the project.
- Only CC0 assets. Record each in `CREDITS.md`. No real airlines, airports, plane makers or liveries, and check invented names against real companies. The FAA may be named, without its seal or any hint of endorsement.
- Prefer data files for definitions, such as `sim/data/aircraft.json` and `sim/data/airlines.json`, where it is easy. Modding is wanted later but must not derail development.
- The README must always say clearly that this is an AI-created game.
- Before a change merges, someone who didn't write it reviews it, with the `reviewer` role. The author fixes what is found, and the reviewer checks the fixes.
- Say what was tested and what was not. Frame rates count only when measured on a real graphics card.

## Commands
```
dotnet test tests -c Release
dotnet run --project tools/SimRunner -c Release -- starter 1 -v     # also: thoughtful, openbox
dotnet build game
dotnet run --project tools/SimRunner -c Release -- campaign 1 14      # seed, days; an automatic beginner plays
dotnet run --project tools/SimRunner -c Release -- field 1 14         # the recreational airfield, same idea
dotnet run --project tools/SimRunner -c Release -- tight              # a crowded small field: who waits, and for what
dotnet run --project tools/SimRunner -c Release -- executive 1 14     # the executive stage, same idea
dotnet run --project tools/SimRunner -c Release -- live 8 3           # directing planes live, a trial: automatic players compared with the timetable
dotnet run --project tools/SimRunner -c Release -- fingerprint        # for speed work: every line must match before and after; also: fingerprint field
dotnet run --project tools/SimRunner -c Release -- bench              # where the time goes; also: bench field, bench vehicles
godot --path game -- --play starter --until 06:50 --shot out.png
```
Run the tests after changing `sim/`. Look at a screenshot after changing `game/`.

## Agents
| Work | Agent |
| --- | --- |
| Mechanics, balance, what to build next | `game-designer` |
| How real airports work | `airport-researcher` |
| Passengers, bags, planes, performance | `simulation-engineer` |
| 3D view, camera, tools, panels | `godot-builder` |
| Models and surfaces | `3d-artist` |
| Testing the game as a player would | `playtester` |
| Checking someone else's change before it merges | `reviewer` |
