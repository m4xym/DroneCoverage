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

	private Node3D drone;
	private Label progress;
	private Timer stepTimer;
	private int visitedCount;

	public override void _Ready()
	{
		drone = GetNode<Node3D>("Drone");
		progress = GetNode<Label>("Progress");
		stepTimer = GetNode<Timer>("StepTimer");

		CreateGrid();
		VisitNextCell();

		stepTimer.Timeout += VisitNextCell;
		stepTimer.Start();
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

	private void VisitNextCell()
	{
		var cell = route[visitedCount];
		var tile = tiles[cell.Column, cell.Row];

		tile.MaterialOverride = visitedMaterial;
		drone.Position = tile.Position + Vector3.Up;

		visitedCount++;
		progress.Text = $"Visited {visitedCount} / {route.Length}";

		if (visitedCount == route.Length)
			stepTimer.Stop();
	}
}
