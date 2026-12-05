using DroneCoverage.Core;
using Godot;
using System.Linq;

public partial class SimulationController : Node3D
{
	private const float CellSize = 10f;
	private const float TileGap = 0.3f;

	private readonly GridCell[] route = SweepRoute.Generate().ToArray();
	private readonly MeshInstance3D[,] tiles =
		new MeshInstance3D[SweepRoute.Side, SweepRoute.Side];

	private readonly StandardMaterial3D visitedMaterial = new()
	{
		AlbedoColor = Colors.LightSeaGreen
	};

	private Node3D drone1;
	private Node3D drone2;
	private GridCell[] route1;
	private GridCell[] route2;
	private int nextIndex;
	private Label progress = null!;
	private Godot.Timer stepTimer = null!;

	private readonly StandardMaterial3D trail1 = new()
	{
		AlbedoColor = Colors.LightSeaGreen
	};

	private readonly StandardMaterial3D trail2 = new()
	{
		AlbedoColor = Colors.Goldenrod
	};

	public override void _Ready()
	{
		drone1 = GetNode<Node3D>("Drone1");
		drone2 = GetNode<Node3D>("Drone2");
		progress = GetNode<Label>("Progress");
		stepTimer = GetNode<Timer>("StepTimer");

		int splitRow = SweepRoute.Side / 2;
		route1 = SweepRoute.Generate(0, splitRow).ToArray();
		route2 = SweepRoute.Generate(splitRow, SweepRoute.Side - splitRow).ToArray();

		CreateGrid();
		stepTimer.Timeout += AdvanceBothDrones;
		stepTimer.Start();
		AdvanceBothDrones();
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

	private void AdvanceBothDrones()
	{
		if (nextIndex < route1.Length)
			VisitCell(drone1, route1[nextIndex], trail1);

		if (nextIndex < route2.Length)
			VisitCell(drone2, route2[nextIndex], trail2);

		nextIndex++;

		int visited1 = System.Math.Min(nextIndex, route1.Length);
		int visited2 = System.Math.Min(nextIndex, route2.Length);
		int totalCells = SweepRoute.Side * SweepRoute.Side;

		progress.Text = $"Visited {visited1 + visited2} / {totalCells}";

		if (visited1 == route1.Length && visited2 == route2.Length)
			stepTimer.Stop();
	}

	private void VisitCell(Node3D drone, GridCell cell, StandardMaterial3D trail)
	{
		var tile = tiles[cell.Column, cell.Row];
		tile.MaterialOverride = trail;
		drone.Position = tile.Position + Vector3.Up;
	}
}
