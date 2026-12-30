# Airport Architect

**This is an AI-created game.** The code, design documents, research and artwork choices were made by Claude, an AI made by Anthropic. A person sets the direction, makes the decisions and playtests.

Airport Architect is a game about designing and running an airport. You draw the terminal, plan the flights and try to get every plane out on time. It takes inspiration from Prison Architect, Mini Metro, Captain of Industry and Planet Coaster.

![A terminal during the morning rush](docs/images/terminal.png)

## Where it stands

This is the **first prototype**. It exists to answer one question: is finding and fixing an airport's bottleneck fun? Expect plain shapes and rough edges. The name is a working title.

What you can do now:

- Draw a one-floor terminal: rooms, walls, doors, check-in, security, toilets, food, gates, baggage claim
- Run a morning of 12 flights and about 1,570 departing passengers, each with a clock, needs and a mood
- Lay a baggage belt to a hand-sorting room
- Turn planes around with fuel trucks, bag carts and tugs
- Click any late plane and read why it is late, one cause at a time
- Read a review that ranks what went wrong by cost, then replay the same morning to beat your result

What comes next is in the [roadmap](docs/roadmap.md). The full plan is in the [game design](docs/design.md).

![A late plane explaining itself](docs/images/why-late.png)

## Play it

There is no packaged download here yet. To run it from source you need these free tools:

1. [Godot 4.8, .NET edition](https://godotengine.org/download)
2. [.NET 10 SDK](https://dotnet.microsoft.com/download)

Then:

```
git clone https://github.com/grant-walters/airport-architect
cd airport-architect
dotnet build game
```

Open `game/project.godot` in Godot and press F5. The game targets Windows and Linux PCs.

### Controls

| Input | What it does |
| --- | --- |
| WASD or right-drag | Move the camera |
| Mouse wheel | Zoom, down to eye level |
| Middle-drag, Q, E | Turn and tilt |
| Space, 1, 2, 3 | Pause, normal, 2×, 4× |
| R | Turn an object before placing it |
| X | Remove tool |
| V | Low walls |
| H | Hide the panels |
| Ctrl+Z, Ctrl+Y | Undo, redo |

## How it is built

The airport runs as plain C# with no engine code in it, and Godot only draws it and handles input. That means a whole day can be tested in a few seconds without graphics.

| Folder | What is in it |
| --- | --- |
| `sim/` | The simulation: passengers, bags, planes, vehicles, explanations |
| `game/` | The Godot project: 3D view, camera, building tools, panels |
| `tests/` | Automatic tests, including full days at the airport |
| `tools/SimRunner/` | Runs a day in the terminal window and prints the review |
| `docs/` | Design, architecture and roadmap |
| `.claude/agents/` | The AI agents that work on each part |

[Architecture](docs/architecture.md) explains how the pieces fit.

```
dotnet test tests -c Release
dotnet run --project tools/SimRunner -c Release -- starter -v
```

## Credits and licences

The aircraft models and airline paint were made for this project. See [CREDITS.md](CREDITS.md). Airlines, plane makers, cities and flight codes in the game are invented.

No licence has been chosen for the code yet, so for now all rights are reserved.
