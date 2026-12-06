using DroneCoverage.Core;
using Godot;
using System.Collections.Generic;

using GridMap = DroneCoverage.Core.GridMap;

public enum SurveyGround
{
    Open,
    Mountain,
    Gorge,
    Woodland,
    Building
}

public sealed class SurveyLandscape
{
    public const int Width = 48;
    public const int Height = 30;
    public const int TilesPerCell = 8;
    public const float CellSize = 12f;

    public const int TileColumns = Width * TilesPerCell;
    public const int TileRows = Height * TilesPerCell;
    public const float TileSize = CellSize / TilesPerCell;
    public const float WorldWidth = Width * CellSize;
    public const float WorldDepth = Height * CellSize;

    private readonly SurveyGround[,] ground = new SurveyGround[Width, Height];

    public GridMap Navigation { get; }

    public int SurveyableTiles =>
        Navigation.TraversableCellCount * TilesPerCell * TilesPerCell;

    public SurveyLandscape()
    {
        var blocked = new List<GridCell>();

        for (int row = 0; row < Height; row++)
        {
            for (int column = 0; column < Width; column++)
            {
                var cell = new GridCell(column, row);
                SurveyGround kind = Classify(column, row);
                ground[column, row] = kind;

                if (kind != SurveyGround.Open)
                    blocked.Add(cell);
            }
        }

        Navigation = new GridMap(Width, Height, blocked);
    }

    public SurveyGround GroundAt(GridCell cell) =>
        ground[cell.Column, cell.Row];

    public static GridCell ParentCell(int tileColumn, int tileRow) =>
        new(tileColumn / TilesPerCell, tileRow / TilesPerCell);

    public static Vector2 CellCenter(GridCell cell) =>
        new(
            (cell.Column + 0.5f) * CellSize - WorldWidth / 2f,
            (cell.Row + 0.5f) * CellSize - WorldDepth / 2f);

    public static Vector2 TileCenter(int column, int row) =>
        new(
            (column + 0.5f) * TileSize - WorldWidth / 2f,
            (row + 0.5f) * TileSize - WorldDepth / 2f);

    public static int TileColumn(float x) =>
        Mathf.Clamp(
            Mathf.FloorToInt((x + WorldWidth / 2f) / TileSize),
            0, TileColumns - 1);

    public static int TileRow(float z) =>
        Mathf.Clamp(
            Mathf.FloorToInt((z + WorldDepth / 2f) / TileSize),
            0, TileRows - 1);

    public float SurfaceHeight(Vector2 point, GridCell cell)
    {
        float x = (point.X + WorldWidth / 2f) / CellSize - 0.5f;
        float y = (point.Y + WorldDepth / 2f) / CellSize - 0.5f;

        float rolling = 1.1f
            + 0.6f * Mathf.Sin(x * 0.28f)
            + 0.4f * Mathf.Cos(y * 0.43f);

        return GroundAt(cell) switch
        {
            SurveyGround.Mountain =>
                rolling + 5f + 32f * Mathf.Max(0f, 1f - RidgeDistance(x, y)),
            SurveyGround.Gorge =>
                -9f + 0.7f * Mathf.Sin(y * 0.7f),
            SurveyGround.Building => 1.25f,
            _ => rolling
        };
    }

    private static SurveyGround Classify(int x, int y)
    {
        if (RidgeDistance(x, y) < 1f)
            return SurveyGround.Mountain;

        int gorgeCenter = 30 + Mathf.RoundToInt(2f * Mathf.Sin(y * 0.36f));

        if (y >= 3 && y <= 26 && y != 13 && y != 14 &&
            Mathf.Abs(x - gorgeCenter) <= 1)
        {
            return SurveyGround.Gorge;
        }

        if ((x >= 35 && x <= 38 && y >= 6 && y <= 8) ||
            (x >= 40 && x <= 43 && y >= 11 && y <= 13) ||
            (x >= 7 && x <= 10 && y >= 20 && y <= 22))
        {
            return SurveyGround.Building;
        }

        int westWood = (x - 21) * (x - 21) + (y - 22) * (y - 22);
        int eastWood = (x - 40) * (x - 40) + (y - 22) * (y - 22);

        if ((westWood < 30 || eastWood < 19) && x % 2 == 0 && y % 2 == 0)
            return SurveyGround.Woodland;

        return SurveyGround.Open;
    }

    private static float RidgeDistance(float x, float y)
    {
        float dx = (x - 14f) / 6f;
        float dy = (y - 9f) / 5f;
        return dx * dx + dy * dy;
    }
}
