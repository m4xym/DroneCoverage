#nullable enable

using DroneCoverage.Core;
using Godot;
using System.Collections.Generic;

using GridMap = DroneCoverage.Core.GridMap;

public partial class CoverageFieldView : Node3D
{
    private const float CellSize = 10f;
    private const int FragmentsPerSide = 4;
    private const float TerraceHeight = 1.4f;
    private const float MaxTerrainHeight = 2f * TerraceHeight;
    private const float FlightHeight = MaxTerrainHeight + 2.4f;
    private const float OverlayLift = 0.04f;
    private const float WallHeight = 4f;
    private const float TreeHeight = 8f;

    private GridMap map = null!;
    private Camera3D camera = null!;
    private float[,] heights = null!;
    private MeshInstance3D?[,] overlays = null!;
    private PlaneMesh overlayMesh = null!;

    private readonly Dictionary<StandardMaterial3D, StandardMaterial3D> trailMaterials = new();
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

        heights = new float[map.Width, map.Height];
        overlays = new MeshInstance3D?[map.Width, map.Height];

        overlayMesh = new PlaneMesh
        {
            Size = Vector2.One * (CellSize - 0.35f)
        };

        BuildTerrain(ground);
        BuildObstacles(trees);
        FitCamera();

        GetViewport().SizeChanged += FitCamera;
    }

    public void ToggleCamera()
    {
        angled = !angled;
        FitCamera();
    }

    public Vector3 DronePosition(GridCell cell)
    {
        var center = CellCenter(cell);
        return new Vector3(center.X, FlightHeight, center.Z);
    }

    public void ColorTile(GridCell cell, StandardMaterial3D material)
    {
        var overlay = overlays[cell.Column, cell.Row];

        if (overlay is null)
        {
            overlay = AddMesh(overlayMesh, CellCenter(cell) + Vector3.Up * OverlayLift);
            overlays[cell.Column, cell.Row] = overlay;
        }

        if (!trailMaterials.TryGetValue(material, out var trail))
        {
            var color = material.AlbedoColor;
            color.A = 0.70f;

            trail = new StandardMaterial3D
            {
                AlbedoColor = color,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            };

            trailMaterials.Add(material, trail);
        }

        overlay.MaterialOverride = trail;
    }

    private void BuildTerrain(MeshInstance3D ground)
    {
        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);

        for (int row = 0; row < map.Height; row++)
        {
            for (int column = 0; column < map.Width; column++)
            {
                int layer = TerrainLayer(column, row);
                heights[column, row] = layer * TerraceHeight;
            }
        }

        for (int row = 0; row < map.Height; row++)
        {
            for (int column = 0; column < map.Width; column++)
            {
                var cell = new GridCell(column, row);
                AddCellSurface(surface, cell);
                AddExposedSides(surface, cell);
            }
        }

        ground.Mesh = surface.Commit();
        ground.MaterialOverride = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 1f
        };
    }

    private int TerrainLayer(int column, int row)
    {
        // Normalized coordinates give different map sizes the same terrain profile.
        float x = (column + 0.5f) / map.Width;
        float z = (row + 0.5f) / map.Height;
        float elevation = 0.68f * x + 0.32f * z
                        + 0.12f * Mathf.Sin(z * Mathf.Tau);

        if (elevation < 0.36f)
            return 0;

        return elevation < 0.65f ? 1 : 2;
    }

    private void AddCellSurface(SurfaceTool surface, GridCell cell)
    {
        var center = CellCenter(cell);
        float left = center.X - CellSize / 2f;
        float back = center.Z - CellSize / 2f;
        float fragmentSize = CellSize / FragmentsPerSide;

        Color baseColor = TerrainLayer(cell.Column, cell.Row) switch
        {
            0 => new Color("#76968b"),
            1 => new Color("#98a67c"),
            _ => new Color("#b2aa8e")
        };

        for (int z = 0; z < FragmentsPerSide; z++)
        {
            for (int x = 0; x < FragmentsPerSide; x++)
            {
                int fragmentX = cell.Column * FragmentsPerSide + x;
                int fragmentZ = cell.Row * FragmentsPerSide + z;
                float variation = FragmentShade(fragmentX, fragmentZ);
                float x0 = left + x * fragmentSize;
                float z0 = back + z * fragmentSize;
                float x1 = x0 + fragmentSize;
                float z1 = z0 + fragmentSize;

                var color = new Color(
                    baseColor.R * variation,
                    baseColor.G * variation,
                    baseColor.B * variation);

                AddQuad(surface,
                    new Vector3(x0, center.Y, z0),
                    new Vector3(x1, center.Y, z0),
                    new Vector3(x1, center.Y, z1),
                    new Vector3(x0, center.Y, z1),
                    Vector3.Up, color);
            }
        }
    }

    private static float FragmentShade(int x, int z)
    {
        // Coordinate-based shading is independent of map generation and run order.
        uint bits = unchecked((uint)x * 73856093u ^ (uint)z * 19349663u);
        bits ^= bits >> 13;
        return 0.88f + (bits % 21u) * 0.01f;
    }

    private void AddExposedSides(SurfaceTool surface, GridCell cell)
    {
        var center = CellCenter(cell);
        float half = CellSize / 2f;

        var nw = center + new Vector3(-half, 0, -half);
        var ne = center + new Vector3(half, 0, -half);
        var se = center + new Vector3(half, 0, half);
        var sw = center + new Vector3(-half, 0, half);

        AddSide(surface, ne, nw, cell.Column, cell.Row - 1, Vector3.Forward);
        AddSide(surface, se, ne, cell.Column + 1, cell.Row, Vector3.Right);
        AddSide(surface, sw, se, cell.Column, cell.Row + 1, Vector3.Back);
        AddSide(surface, nw, sw, cell.Column - 1, cell.Row, Vector3.Left);
    }

    private void AddSide(
        SurfaceTool surface, Vector3 a, Vector3 b,
        int neighborColumn, int neighborRow, Vector3 normal)
    {
        float bottom = map.Contains(new GridCell(neighborColumn, neighborRow))
            ? heights[neighborColumn, neighborRow]
            : -0.7f;

        if (bottom >= a.Y)
            return;

        var lowerA = new Vector3(a.X, bottom, a.Z);
        var lowerB = new Vector3(b.X, bottom, b.Z);

        AddQuad(surface, a, b, lowerB, lowerA, normal, new Color("#756d59"));
    }

    private static void AddQuad(
        SurfaceTool surface, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Vector3 normal, Color color)
    {
        surface.SetNormal(normal);
        surface.SetColor(color);

        surface.AddVertex(a);
        surface.AddVertex(b);
        surface.AddVertex(c);
        surface.AddVertex(a);
        surface.AddVertex(c);
        surface.AddVertex(d);
    }

    private void BuildObstacles(IReadOnlySet<GridCell> trees)
    {
        var wallMesh = new BoxMesh
        {
            Size = new Vector3(CellSize, WallHeight, CellSize),
            Material = Material(new Color("#887868"))
        };

        var trunkMesh = new CylinderMesh
        {
            TopRadius = 0.65f,
            BottomRadius = 0.9f,
            Height = 3f,
            RadialSegments = 8,
            Material = Material(new Color("#674b36"))
        };

        var canopyMesh = new CylinderMesh
        {
            TopRadius = 0f,
            BottomRadius = 3.8f,
            Height = 6f,
            RadialSegments = 8,
            Material = Material(new Color("#32674a"))
        };

        for (int row = 0; row < map.Height; row++)
        {
            for (int column = 0; column < map.Width; column++)
            {
                var cell = new GridCell(column, row);
                if (map.IsTraversable(cell))
                    continue;

                var center = CellCenter(cell);

                if (trees.Contains(cell))
                {
                    AddMesh(trunkMesh, center + Vector3.Up * 1.5f);
                    AddMesh(canopyMesh, center + Vector3.Up * 5f);
                }
                else
                {
                    // Even the lowest wall extends above survey altitude.
                    float top = FlightHeight + WallHeight / 2f;
                    float height = top - center.Y;

                    var wall = AddMesh(wallMesh, center + Vector3.Up * (height / 2f));
                    wall.Scale = new Vector3(1f, height / WallHeight, 1f);
                }
            }
        }
    }

    private Vector3 CellCenter(GridCell cell) =>
        new(
            (cell.Column - (map.Width - 1) / 2f) * CellSize,
            heights[cell.Column, cell.Row],
            (cell.Row - (map.Height - 1) / 2f) * CellSize);

    private MeshInstance3D AddMesh(Mesh mesh, Vector3 position)
    {
        var instance = new MeshInstance3D { Mesh = mesh, Position = position };
        AddChild(instance);
        return instance;
    }

    private static StandardMaterial3D Material(Color color) =>
        new() { AlbedoColor = color, Roughness = 1f };

    private void FitCamera()
    {
        var viewport = GetViewport().GetVisibleRect().Size;
        if (viewport.X <= 0 || viewport.Y <= 0)
            return;

        float width = map.Width * CellSize;
        float depth = map.Height * CellSize;
        float bottom = -0.7f;
        float top = MaxTerrainHeight + TreeHeight;
        float height = top - bottom;
        var center = new Vector3(0, (top + bottom) / 2f, 0);

        var direction = angled
            ? new Vector3(0.65f, 1.15f, 1f).Normalized()
            : Vector3.Up;

        float distance = new Vector3(width, height, depth).Length() + 10f;
        camera.Position = center + direction * distance;
        camera.LookAt(ToGlobal(center), angled ? Vector3.Up : Vector3.Forward);
        camera.Projection = Camera3D.ProjectionType.Orthogonal;
        camera.KeepAspect = Camera3D.KeepAspectEnum.Height;
        camera.Far = distance * 2f;

        var right = camera.Transform.Basis.X;
        var up = camera.Transform.Basis.Y;

        float projectedWidth =
            Mathf.Abs(right.X) * width +
            Mathf.Abs(right.Y) * height +
            Mathf.Abs(right.Z) * depth;

        float projectedHeight =
            Mathf.Abs(up.X) * width +
            Mathf.Abs(up.Y) * height +
            Mathf.Abs(up.Z) * depth;

        float aspect = viewport.X / viewport.Y;
        camera.Size = 1.1f * Mathf.Max(projectedHeight, projectedWidth / aspect);
    }
}
