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

Set **Map Width** and **Map Height** to 10, select **Open** for **Map Layout**, and empty **Tree Cells**. Choose **Contiguous Sweep**, set **Drone Count** to 3, **Failed Drone Number** to 2, and **Failure Tick** to 10. A failure at tick 10 takes effect after the tenth move. Use drone number 0 for a baseline without failure.

| Trial | Expected outcome |
|---|---|
| No failure | 100 cells covered at tick 33 with 97 fleet moves. |
| Drone2 fails, recovery off | 78 cells covered at tick 33 with 75 fleet moves. |
| Drone2 fails, recovery on | The same 78 cells are covered at tick 33. A surviving drone then takes over the remaining 22 cells. |

Recovery begins after surviving drones finish their original routes. The simulation chooses a helper closest to an uncovered cell by shortest legal travel distance, extends its route, and counts recovered cells as the helper reaches them.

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
