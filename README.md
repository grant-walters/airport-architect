# Airport Architect

**This is an AI-created game.** The code, design documents, research and artwork choices were made by Claude, an AI made by Anthropic. A person sets the direction, makes the decisions and playtests.

Airport Architect is a game about designing and running an airport. You draw the terminal, plan the flights and try to get every plane out on time. It takes inspiration from Prison Architect, Mini Metro, Captain of Industry, Planet Coaster and the Two Point series.

![A small regional airport on its fourteenth day](docs/images/terminal.png)

## Where it stands

This is the **fourth playtest build**, the start of a campaign. It is early: expect plain shapes, rough edges and numbers that still need balancing. The name is a working title.

What you can do now:

- Name your airport, choose its three-letter code, and grow it from a private airfield to a regional airport with airlines
- Accept, haggle over and schedule flight offers. Each contract flies every day, and airlines remember how you treated them
- Earn fees, take grants, borrow from the bank and face the city if you run out of money
- Draw a one-floor terminal: rooms, walls, doors, check-in, security, toilets, food, gates, baggage claim
- Pause to plan and watch it get built when the clock runs again. Time never stops by itself, and every flight pays as it leaves
- Move anything you have built, and put gates in any outside wall
- Lengthen the runway, add stands and car parks, and place a fire station that has to reach the runway in time
- Handle an engine fire or a fuel spill when one happens
- Click any late plane and read why it is late, one cause at a time
- Play a sandbox with unlimited money, or practice one busy morning of 12 flights again and again
- Save and load, even in the middle of a day

What comes next is in the [roadmap](docs/roadmap.md). The full plan is in the [game design](docs/design.md).

![A plane explaining what it is waiting for](docs/images/why-late.png)

![Fire trucks at an engine fire on the runway](docs/images/engine-fire.png)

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
| Space, 1 to 6 | Pause, then 1×, 2×, 4×, 10×, and 30× and 100× in quiet hours |
| M | Move something you have built |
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
dotnet run --project tools/SimRunner -c Release -- campaign 1 14     # an automatic beginner plays 14 days
```

## License and credits

The aircraft models and airline paint were made for this project. See [CREDITS.md](CREDITS.md). Airlines, plane makers, cities and flight codes in the game are invented.

The game is open source, and both parts of it are free to use, change and share:

- **Code**, including the shaders and the scripts that make the models: [MIT](LICENSE). Keep the copyright notice.
- **Models, paint, pictures and other art**: [CC0](LICENSE-ART), which means public domain. No credit needed.

Anything that came from someone else keeps its own license, listed in CREDITS.md.
