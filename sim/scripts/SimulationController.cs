using DroneCoverage.Core;
using Godot;

public enum AllocationStrategy
{
	RowBands = 0,
	ContiguousSweep = 1
}

public partial class SimulationController : Node3D
{
	private const float CellSize = 10f;
	private const float TileGap = 0.3f;

	[Export(PropertyHint.Range, "1,10,1")]
	public int DroneCount { get; set; } = 2;
	[Export]
	public AllocationStrategy Strategy { get; set; } = AllocationStrategy.RowBands;

	private readonly MeshInstance3D[,] tiles =
		new MeshInstance3D[SweepRoute.Side, SweepRoute.Side];

	private Node3D[] drones = null!;
	private GridCell[][] routes = null!;
	private StandardMaterial3D[] trails = null!;
	private Label progress = null!;
	private Godot.Timer stepTimer = null!;

	private int nextIndex;
	private int visitedCells;

	public override void _Ready()
	{
		progress = GetNode<Label>("Progress");
		stepTimer = GetNode<Godot.Timer>("StepTimer");

		routes = Strategy switch
		{
			AllocationStrategy.RowBands => RowBandPlanner.Plan(DroneCount),
			AllocationStrategy.ContiguousSweep => ContiguousSweepPlanner.Plan(DroneCount),
			_ => throw new System.ArgumentOutOfRangeException(nameof(Strategy))
		};

		drones = new Node3D[routes.Length];
		trails = new StandardMaterial3D[routes.Length];

		var firstDrone = GetNode<Node3D>("Drone1");
		drones[0] = firstDrone;

		for (int i = 1; i < drones.Length; i++)
		{
			var drone = (Node3D)firstDrone.Duplicate();
			drone.Name = $"Drone{i + 1}";
			AddChild(drone);
			drones[i] = drone;
		}

		for (int i = 0; i < trails.Length; i++)
		{
			trails[i] = new StandardMaterial3D
			{
				AlbedoColor = TrailColor(i)
			};
		}

		CreateGrid();
		stepTimer.Timeout += AdvanceFleet;
		stepTimer.Start();
		AdvanceFleet();
	}

	private static Color TrailColor(int index)
	{
		return index switch
		{
			0 => Colors.LightSeaGreen,
			1 => Colors.Goldenrod,
			_ => Color.FromHsv((0.65f + (index - 2) * 0.618034f) % 1f, 0.7f, 0.9f)
		};
	}

	private void CreateGrid()
	{
		var tileMesh = new PlaneMesh
		{
			Size = Vector2.One * (CellSize - TileGap),
			Material = new StandardMaterial3D
			{
				AlbedoColor = Colors.SlateGray
			}
		};

		for (int row = 0; row < SweepRoute.Side; row++)
		{
			for (int column = 0; column < SweepRoute.Side; column++)
			{
				var tile = new MeshInstance3D
				{
					Mesh = tileMesh,
					Position = CellCenter(column, row)
				};

				tiles[column, row] = tile;
				AddChild(tile);
			}
		}
	}

	private static Vector3 CellCenter(int column, int row)
	{
		float middle = (SweepRoute.Side - 1) / 2f;

		return new Vector3(
			(column - middle) * CellSize,
			0.05f,
			(row - middle) * CellSize
		);
	}

	private void AdvanceFleet()
	{
		for (int i = 0; i < drones.Length; i++)
		{
			if (nextIndex >= routes[i].Length)
				continue;

			VisitCell(drones[i], routes[i][nextIndex], trails[i]);
			visitedCells++;
		}

		int totalCells = SweepRoute.Side * SweepRoute.Side;
		progress.Text =
			$"Visited {visitedCells} / {totalCells}\n" +
			$"Movement ticks: {nextIndex}";

		nextIndex++;

		if (visitedCells == totalCells)
			stepTimer.Stop();
	}

	private void VisitCell(Node3D drone, GridCell cell, StandardMaterial3D trail)
	{
		var tile = tiles[cell.Column, cell.Row];
		tile.MaterialOverride = trail;
		drone.Position = tile.Position + Vector3.Up;
	}
}
