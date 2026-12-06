using DroneCoverage.Core;
using Godot;
using System.Collections.Generic;

using GridMap = DroneCoverage.Core.GridMap;

public partial class CoverageFieldView : Node3D
{
    private const float CellSize = 10f;
    private const float TileGap = 0.3f;
    private const float TreeHeight = 8f;

    private GridMap map = null!;
    private Camera3D camera = null!;
    private MeshInstance3D[,] tiles = null!;
    private bool angled;

    public void Build(
        GridMap field,
        IReadOnlySet<GridCell> trees,
        MeshInstance3D ground,
        Camera3D fieldCamera,
        bool startAngled)
    {
        map = field;
        camera = fieldCamera;
        angled = startAngled;
        tiles = new MeshInstance3D[map.Width, map.Height];

        ground.Mesh = new PlaneMesh
        {
            Size = new Vector2(map.Width * CellSize, map.Height * CellSize),
            Material = Material(new Color("#374047"))
        };

        var tileMesh = new PlaneMesh
        {
            Size = Vector2.One * (CellSize - TileGap),
            Material = Material(new Color("#89989a"))
        };

        var blockedGround = Material(new Color("#585849"));

        var wallMesh = new BoxMesh
        {
            Size = new Vector3(CellSize, 5f, CellSize),
            Material = Material(new Color("#a49480"))
        };

        var trunkMesh = new CylinderMesh
        {
            TopRadius = 0.7f,
            BottomRadius = 0.9f,
            Height = 3f,
            RadialSegments = 8,
            Material = Material(new Color("#735039"))
        };

        var canopyMesh = new CylinderMesh
        {
            TopRadius = 0f,
            BottomRadius = 3.8f,
            Height = 6f,
            RadialSegments = 8,
            Material = Material(new Color("#38734d"))
        };

        for (int row = 0; row < map.Height; row++)
        {
            for (int column = 0; column < map.Width; column++)
            {
                var cell = new GridCell(column, row);
                var center = CellCenter(cell);
                var tile = AddMesh(tileMesh, center);
                tiles[column, row] = tile;

                if (map.IsTraversable(cell))
                    continue;

                tile.MaterialOverride = blockedGround;

                if (trees.Contains(cell))
                {
                    AddMesh(trunkMesh, center + Vector3.Up * 1.5f);
                    AddMesh(canopyMesh, center + Vector3.Up * 5f);
                }
                else
                {
                    AddMesh(wallMesh, center + Vector3.Up * 2.5f);
                }
            }
        }

        FitCamera();
        GetViewport().SizeChanged += FitCamera;
    }

    public void ToggleCamera()
    {
        angled = !angled;
        FitCamera();
    }

    public Vector3 DronePosition(GridCell cell) =>
        CellCenter(cell) + Vector3.Up * 2f;

    public void ColorTile(GridCell cell, StandardMaterial3D material)
    {
        tiles[cell.Column, cell.Row].MaterialOverride = material;
    }

    private static StandardMaterial3D Material(Color color) =>
        new() { AlbedoColor = color, Roughness = 1f };

    private MeshInstance3D AddMesh(Mesh mesh, Vector3 position)
    {
        var instance = new MeshInstance3D { Mesh = mesh, Position = position };
        AddChild(instance);
        return instance;
    }

    private Vector3 CellCenter(GridCell cell) =>
        new(
            (cell.Column - (map.Width - 1) / 2f) * CellSize,
            0.05f,
            (cell.Row - (map.Height - 1) / 2f) * CellSize);

    private void FitCamera()
    {
        var viewport = GetViewport().GetVisibleRect().Size;
        if (viewport.X <= 0 || viewport.Y <= 0)
            return;

        float width = map.Width * CellSize;
        float depth = map.Height * CellSize;
        float height = TreeHeight + 0.1f;
        var center = new Vector3(0, height / 2f, 0);

        var direction = angled
            ? new Vector3(0.65f, 1.15f, 1f).Normalized()
            : Vector3.Up;

        // Looking straight down requires a horizontal camera-up vector.
        var up = angled ? Vector3.Up : Vector3.Forward;
        float distance = new Vector3(width, height, depth).Length() + 10f;

        camera.Position = center + direction * distance;
        camera.LookAt(ToGlobal(center), up);
        camera.Projection = Camera3D.ProjectionType.Orthogonal;
        camera.KeepAspect = Camera3D.KeepAspectEnum.Height;
        camera.Far = distance * 2f;

        var right = camera.Transform.Basis.X;
        var cameraUp = camera.Transform.Basis.Y;

        // Project the field's bounding box onto the camera's horizontal
        // and vertical axes. This also fits a wide field in a narrow window.
        float projectedWidth =
            Mathf.Abs(right.X) * width +
            Mathf.Abs(right.Y) * height +
            Mathf.Abs(right.Z) * depth;

        float projectedHeight =
            Mathf.Abs(cameraUp.X) * width +
            Mathf.Abs(cameraUp.Y) * height +
            Mathf.Abs(cameraUp.Z) * depth;

        float aspect = viewport.X / viewport.Y;
        camera.Size = 1.1f * Mathf.Max(projectedHeight, projectedWidth / aspect);
    }
}
