using DroneCoverage.Core;
using Godot;
using System.Linq;
using GridMap = DroneCoverage.Core.GridMap;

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

	[Export(PropertyHint.Range, "1,64,1")]
	public int MapWidth { get; set; } = GridMap.DefaultSide;

	[Export(PropertyHint.Range, "1,64,1")]
	public int MapHeight { get; set; } = GridMap.DefaultSide;

	[Export(PropertyHint.Range, "1,64,1")]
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

	[Export(PropertyHint.Range, "0,100,1")]
	public int FailedDroneNumber { get; set; }

	[Export(PropertyHint.Range, "0,200,1")]
	public int FailureTick { get; set; } = 10;

	[Export]
	public bool EnableRecovery { get; set; }

	private GridMap map = null!;
	private MeshInstance3D[,] tiles = null!;
	private Node3D[] drones = null!;
	private StandardMaterial3D[] trails = null!;
	private Label progress = null!;
	private Godot.Timer stepTimer = null!;
	private FleetSimulation simulation = null!;
	private string runStatus = "";

	public override void _Ready()
	{
		progress = GetNode<Label>("Progress");
		stepTimer = GetNode<Godot.Timer>("StepTimer");

		map = new GridMap(MapWidth, MapHeight);
		tiles = new MeshInstance3D[map.Width, map.Height];
		CreateGrid();

		if (Strategy == AllocationStrategy.VoronoiPreview)
		{
			ShowVoronoiPreview();
			return;
		}

		GridCell[][] routes;

		try
		{
			routes = Strategy switch
			{
				AllocationStrategy.RowBands => RowBandPlanner.Plan(map, DroneCount),
				AllocationStrategy.ContiguousSweep =>
					ContiguousSweepPlanner.Plan(map, DroneCount),
				AllocationStrategy.VoronoiTreeWalk =>
					VoronoiTreeWalkPlanner.Plan(map, GetVoronoiStarts()),
				_ => throw new System.ArgumentOutOfRangeException(nameof(Strategy))
			};
		}
		catch (System.Exception error) when (
			error is System.ArgumentException or System.InvalidOperationException)
		{
			ShowError($"Cannot plan routes\n{error.Message}");
			return;
		}

		if (FailedDroneNumber < 0 || FailedDroneNumber > routes.Length)
		{
			ShowError($"Choose a failed drone from 1 to {routes.Length}, or 0 for none.");
			return;
		}

		simulation = new FleetSimulation(map, routes);
		CreateFleet(simulation.DroneCount);

		stepTimer.Timeout += AdvanceFleet;
		UpdateRun();

		if (!simulation.IsFinished)
			stepTimer.Start();
	}

	private GridCell[] GetVoronoiStarts() =>
		VoronoiStarts.Select(point => new GridCell(point.X, point.Y)).ToArray();

	private void ShowError(string message)
	{
		GetNode<Node3D>("Drone1").Hide();
		progress.Text = message;
	}

	private void CreateGrid()
	{
		GetNode<MeshInstance3D>("Ground").Mesh = new PlaneMesh
		{
			Size = new Vector2(map.Width * CellSize, map.Height * CellSize)
		};

		FitCamera();
		GetViewport().SizeChanged += FitCamera;

		var tileMesh = new PlaneMesh
		{
			Size = Vector2.One * (CellSize - TileGap),
			Material = new StandardMaterial3D { AlbedoColor = Colors.SlateGray }
		};

		for (int row = 0; row < map.Height; row++)
		{
			for (int column = 0; column < map.Width; column++)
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

	private void FitCamera()
	{
		var size = GetViewport().GetVisibleRect().Size;
		if (size.X <= 0 || size.Y <= 0)
			return;

		var camera = GetNode<Camera3D>("Camera3D");
		camera.KeepAspect = Camera3D.KeepAspectEnum.Height;

		float aspect = size.X / size.Y;
		float fieldWidth = map.Width * CellSize;
		float fieldHeight = map.Height * CellSize;

		camera.Size = 1.1f * Mathf.Max(fieldHeight, fieldWidth / aspect);
	}

	private Vector3 CellCenter(int column, int row)
	{
		float middleColumn = (map.Width - 1) / 2f;
		float middleRow = (map.Height - 1) / 2f;

		return new Vector3(
			(column - middleColumn) * CellSize,
			0.05f,
			(row - middleRow) * CellSize);
	}

	private static Color TrailColor(int index) => index switch
	{
		0 => Colors.LightSeaGreen,
		1 => Colors.Goldenrod,
		_ => Color.FromHsv((0.65f + (index - 2) * 0.618034f) % 1f, 0.7f, 0.9f)
	};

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
		simulation.Advance();
		UpdateRun();
	}

	private void UpdateRun()
	{
		if (FailedDroneNumber > 0 && simulation.Tick == FailureTick)
		{
			simulation.FailDrone(FailedDroneNumber - 1);
			runStatus = $"Drone{FailedDroneNumber} stopped at tick {simulation.Tick}";
		}

		if (simulation.IsFinished && EnableRecovery && simulation.TryAssignRecovery())
			runStatus += $"\nRecovery assigned at tick {simulation.Tick}";

		for (int i = 0; i < simulation.DroneCount; i++)
			VisitCell(drones[i], simulation.Position(i), trails[i]);

		progress.Text =
			$"Visited {simulation.CoveredCells} / {simulation.TargetCellCount}\n" +
			$"Movement ticks: {simulation.Tick}\n" +
			$"Fleet moves: {simulation.TotalMoves}";

		if (simulation.FullCoverageTick is int tick)
			progress.Text += $"\nFull coverage at tick {tick}";

		if (runStatus.Length > 0)
			progress.Text += $"\n{runStatus}";

		if (simulation.IsFinished)
			stepTimer.Stop();
	}

	private void VisitCell(Node3D drone, GridCell cell, StandardMaterial3D trail)
	{
		var tile = tiles[cell.Column, cell.Row];
		tile.MaterialOverride = trail;
		drone.Position = tile.Position + Vector3.Up;
	}

	private void ShowVoronoiPreview()
	{
		var starts = GetVoronoiStarts();
		int[,] owners;

		try
		{
			owners = VoronoiPartition.AssignOwners(map, starts);
		}
		catch (System.ArgumentException error)
		{
			ShowError($"Invalid Voronoi starts\n{error.Message}");
			return;
		}

		CreateFleet(starts.Length);
		var counts = new int[starts.Length];

		for (int row = 0; row < map.Height; row++)
		{
			for (int column = 0; column < map.Width; column++)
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
