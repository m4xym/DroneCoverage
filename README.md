# DroneCoverage

## Run the project

Use the .NET 10 SDK for the solution, tests, and experiment runner. The desktop simulation and Core target .NET 8. For the interactive scene, use the Godot .NET editor matching the project's Godot.NET.Sdk 4.7.2.

From the repository root:

```bash
dotnet test tests/DroneCoverage.Core.Tests/DroneCoverage.Core.Tests.csproj
dotnet build DroneCoverage.slnx
```

Open `sim/project.godot` in Godot .NET and press **F5**, or run `godot --path sim` from the repository root using the .NET-enabled executable. The project opens the survey settings menu. Choose **Start survey** to enter the map. Use **Space** to pause or resume, **+** and **−** to change playback speed, the mouse wheel to zoom, and middle-drag to pan.

## Planning modes

| Strategy | Fleet configuration | Behavior |
|---|---|---|
| Row Bands | Drone Count, 1–map height | Assign whole rows to each drone. Each route sweeps back and forth across its band. |
| Contiguous Sweep | Drone Count, 1–map height | Split one continuous field sweep into sections whose lengths differ by at most one cell. |
| Voronoi Preview | One entry per drone in Voronoi Starts | Color each cell by its nearest starting point using squared Euclidean distance. Ties go to the earlier entry. |
| Voronoi Tree Walk | Same starting points as the preview | Walk a depth-first tree through each territory, backtrack, and return to the starting cell. The planner reports a territory that cannot be covered using edge-adjacent moves. |
| Obstacle Tree Walk | One entry per drone in Voronoi Starts | Assign reachable cells by breadth-first search and walk each resulting tree. |

## Saved wall and grove scenario

For the wall-and-grove example, open `sim/scenes/Main.tscn`, select the root, set **Map Layout** to **Wall With Gap**, and press **F6** to run that scene. The wall at column 9 has a passage at row 8. Three trees occupy (13,3), (14,3), and (14,4), leaving 226 survey cells. The drones start at (0,0) and (19,0). Drone2 stops at tick 10 and recovery is enabled. Press V to switch views. Compare the HUD with the ObstacleTreeWalk row in the experiment CSV.

## Reproduce a drone failure

Set **Map Width** and **Map Height** to 10, select **Open** for **Map Layout**, and empty **Tree Cells**. Choose **Contiguous Sweep**, set **Drone Count** to 3, **Failed Drone Numbers** to [2], and **Failure Tick** to 10. A failure at tick 10 takes effect after the tenth move. Clear the failed drone list for a baseline without failure.

| Trial | Expected outcome |
|---|---|
| No failure | 100 cells covered at tick 33 with 97 fleet moves. |
| Drone2 fails, recovery off | 78 cells covered at tick 33 with 75 fleet moves. |
| Drone2 fails, recovery on | An idle surviving drone takes over unfinished cells and the fleet reaches full coverage. |

In Survey setup, enter comma-separated failures as `drone@tick`, for example `2@10, 4@35`. A bare ID uses **Default tick / random max**. An empty list disables failures. **Randomize failures** draws distinct drones and assigns ticks from zero through that maximum. It draws ticks without replacement until the range is exhausted. Enter a count for an exact-size draw, or leave the count blank to randomize the count as well. Restart replays the applied schedule. Tick zero is spawn time. Failures sharing a tick are processed together before recovery assignments. If the flight ends early, the summary identifies missed failures.

With recovery enabled, a survivor that has finished its route can take over on the failure tick. If all survivors are busy, assignment happens when the first one finishes. For multiple abandoned areas, the simulator matches idle survivors to the closest unclaimed work by shortest traversable path. It excludes visited cells and cells still scheduled on a healthy route. Other drones continue their surveys.

## Export experiments

```bash
dotnet run --project tools/DroneCoverage.Experiments
dotnet run --project tools/DroneCoverage.Experiments -- run-02.csv
```

From the repository root, the default output is `artifacts/experiments/coverage-results.csv`. The optional argument is a CSV filename within that directory. Reusing a filename replaces its contents.

The runner writes 17 trials covering row bands and contiguous sweeps, paired failures with recovery on and off at ticks 0, 10, and 20, a three-drone Voronoi tree walk, a solo-drone failure, and the saved wall and grove scenario. Compare trials with the same strategy, fleet, and failure tick to measure recovery cost.

- **Covered cells** counts distinct visited cells. A revisit still costs one move.
- **Full coverage tick** records the first tick at which every cell has been visited. It stays empty for incomplete runs.
- **Finish tick** records when movement ends. A closed tree walk may continue after full coverage while drones return home.
- **Total moves** sums individual drone moves across the fleet. **Recovery start tick** and **covered at recovery start** identify the state when a helper receives work.

## Repository layout

| Path | Responsibility |
|---|---|
| `src/DroneCoverage.Core/` | Grid coordinates, territory assignment, route planning, fleet execution, and recovery |
| `sim/` | Godot scene, Inspector settings, drone and tile rendering, and HUD |
| `tests/DroneCoverage.Core.Tests/` | xUnit tests for partitions, routes, movement, failure, and recovery |
| `tools/DroneCoverage.Experiments/` | Headless scenarios and CSV export |

## Survey statistics and matched planner experiments

In Survey Flight, press **N** to cycle through drones. The HUD divides the selected drone's unique observed tiles of each terrain category by all eligible tiles of that category. An absent or entirely ineligible category displays N/A. Buildings appear as a distinct count. When the flight ends, the in-scene summary shows fleet totals and one row per drone. Use **Back to map** to dismiss the summary and **S** to reopen it. Leave Drone starts blank to choose a distinct random surveyable tile for each drone at launch, or click **Randomize positions** to preview and edit the coordinates. Restart replays the applied positions. In Survey Flight, sweep drones travel from their starts to the assigned sweep. The standalone window can be resized by dragging its border. A building counts when the swept sensor disk touches its ground-floor footprint, including at spawn. Each rendered building counts once per observer. Wall segments are separate landmarks and do not count as buildings.

Run the randomized benchmark from the repository root. An optional integer seed controls placement and failure schedules. The default is 2026.

```bash
dotnet run --project tools/DroneCoverage.Experiments -- --survey
dotnet run --project tools/DroneCoverage.Experiments -- --survey --seed 73
```

Open `artifacts/experiments/survey-randomized/report.html` in a browser. The standalone Ukrainian report embeds its data and works offline. Filter the aggregate distributions by map type and recovery mode, then select a scenario to inspect its coverage curves, failure markers, obstacle map, and actual starts. The older plotting script reads the archived fixed-start CSV format under `artifacts/experiments/survey/`.

Each batch uses four drones, two distinct failed IDs, and two distinct failure ticks sampled without replacement from 2–18 inclusive. Each of eight fixed 20 × 13 maps (passage and woodland, seeds 42, 137, 2026 and 9001) receives five draws. All four planners use the same ordered start cells and failure schedule in each draw, with recovery both disabled and enabled: 320 runs. The map stays fixed across draws. Disconnected discrete Voronoi assignments trigger a redraw for all planners. Sweep drones fly from their sampled position to the start of their assigned sweep. The grid benchmark treats walls and groves as blocked and measures the same swept footprint as the interactive survey scene (radius 9, speed 48 world units/s).

`runs.csv` records scenario and draw seeds, actual starts, planned/applied/missed failures (drone@tick), first recovery assignment, and final metrics. Join `coverage.csv` by run ID. Time to 95% is the first qualifying 0.25-second sample; a missed run has a blank time. Distance includes all fleet movement to route completion. Overlap is the percentage of eligible tiles observed by two or more drones. Running another batch replaces these output files.
