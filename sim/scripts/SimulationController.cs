using DroneCoverage.Core;
using Godot;
using System.Linq;

public enum AllocationStrategy
{
	RowBands = 0,
	ContiguousSweep = 1,
	VoronoiPreview = 2,
	VoronoiTreeWalk = 3
}

public partial class SimulationController : Node3D
{
	private const float CellSize = 10f;
	private const float TileGap = 0.3f;

	[Export(PropertyHint.Range, "1,10,1")]
	public int DroneCount { get; set; } = 2;

	[Export]
	public AllocationStrategy Strategy { get; set; } = AllocationStrategy.RowBands;

	[Export]
	public Godot.Collections.Array<Vector2I> VoronoiStarts { get; set; } = new()
	{
		new Vector2I(0, 0),
		new Vector2I(9, 0),
		new Vector2I(0, 9)
	};

	private readonly MeshInstance3D[,] tiles =
		new MeshInstance3D[SweepRoute.Side, SweepRoute.Side];

	private Node3D[] drones = null!;
	private GridCell[][] routes = null!;
	private StandardMaterial3D[] trails = null!;
	private Label progress = null!;
	private Godot.Timer stepTimer = null!;

	private readonly System.Collections.Generic.HashSet<GridCell> covered = new();
	private int totalMoves;
	private int finalTick;
	private int? coverageTick;

	private int nextIndex;

	public override void _Ready()
	{
		progress = GetNode<Label>("Progress");
		stepTimer = GetNode<Timer>("StepTimer");
		CreateGrid();

		if (Strategy == AllocationStrategy.VoronoiPreview)
		{
			ShowVoronoiPreview();
			return;
		}

		try
		{
			routes = Strategy switch
			{
				AllocationStrategy.RowBands => RowBandPlanner.Plan(DroneCount),
				AllocationStrategy.ContiguousSweep => ContiguousSweepPlanner.Plan(DroneCount),
				AllocationStrategy.VoronoiTreeWalk => VoronoiTreeWalkPlanner.Plan(
					VoronoiStarts.Select(p => new GridCell(p.X, p.Y)).ToArray()),
				_ => throw new System.ArgumentOutOfRangeException(nameof(Strategy))
			};
		}
		catch (System.Exception error) when (
		error is System.ArgumentException or System.InvalidOperationException)
		{
			GetNode<Node3D>("Drone1").Hide();
			progress.Text = $"Cannot plan routes\n{error.Message}";
			return;
		}

		finalTick = routes.Max(route => route.Length) - 1;

		CreateFleet(routes.Length);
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

	private void CreateFleet(int count)
	{
		drones = new Node3D[count];
		trails = new StandardMaterial3D[count];

		var firstDrone = GetNode<Node3D>("Drone1");
		drones[0] = firstDrone;

		for (int i = 1; i < count; i++)
		{
			var drone = (Node3D)firstDrone.Duplicate();
			drone.Name = $"Drone{i + 1}";
			AddChild(drone);
			drones[i] = drone;
		}

		for (int i = 0; i < count; i++)
		{
			trails[i] = new StandardMaterial3D
			{
				AlbedoColor = TrailColor(i)
			};
		}
	}

	private void AdvanceFleet()
	{
		int tick = nextIndex;

		for (int i = 0; i < drones.Length; i++)
		{
			if (tick >= routes[i].Length)
				continue;

			GridCell cell = routes[i][tick];
			VisitCell(drones[i], cell, trails[i]);
			covered.Add(cell);

			if (tick > 0)
				totalMoves++;
		}

		int totalCells = SweepRoute.Side * SweepRoute.Side;

		if (covered.Count == totalCells && coverageTick is null)
			coverageTick = tick;

		progress.Text =
			$"Visited {covered.Count} / {totalCells}\n" +
			$"Movement ticks: {tick}\n" +
			$"Fleet moves: {totalMoves}";

		if (coverageTick.HasValue)
			progress.Text += $"\nFull coverage at tick {coverageTick.Value}";

		if (tick == finalTick)
			stepTimer.Stop();

		nextIndex++;
	}

	private void VisitCell(Node3D drone, GridCell cell, StandardMaterial3D trail)
	{
		var tile = tiles[cell.Column, cell.Row];
		tile.MaterialOverride = trail;
		drone.Position = tile.Position + Vector3.Up;
	}

	private void ShowVoronoiPreview()
	{
		var starts = VoronoiStarts
			.Select(point => new GridCell(point.X, point.Y))
			.ToArray();

		int[,] owners;
		try
		{
			owners = VoronoiPartition.AssignOwners(starts);
		}
		catch (System.ArgumentException error)
		{
			GetNode<Node3D>("Drone1").Hide();
			progress.Text = $"Invalid Voronoi starts\n{error.Message}";
			return;
		}

		CreateFleet(starts.Length);
		var counts = new int[starts.Length];

		for (int row = 0; row < SweepRoute.Side; row++)
		{
			for (int column = 0; column < SweepRoute.Side; column++)
			{
				int owner = owners[column, row];
				tiles[column, row].MaterialOverride = trails[owner];
				counts[owner]++;
			}
		}

		for (int i = 0; i < starts.Length; i++)
		{
			var start = starts[i];
			drones[i].Position = tiles[start.Column, start.Row].Position + Vector3.Up;
		}

		var lines = counts.Select((count, i) => $"Drone{i + 1}: {count} cells");
		progress.Text = "Assigned territory\n" + string.Join("\n", lines);
	}
}
