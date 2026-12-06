namespace DroneCoverage.Core.Tests;

public class SeededMapTests
{
    [Fact]
    public void VersionOneSeedZeroHasAKnownPassage()
    {
        var starts = new[] { new GridCell(0, 0), new GridCell(4, 0) };
        var field = ScenarioMap.Generate(5, 4, FieldLayout.SeededPassage, 0, starts);

        Assert.Equal(1, ScenarioMap.GeneratorVersion);
        Assert.Empty(field.Trees);
        Assert.Equal(17, field.Map.TraversableCellCount);

        // Seed zero chooses interior column 1 and gap row 1.
        for (int row = 0; row < 4; row++)
        {
            for (int column = 0; column < 5; column++)
            {
                bool expected = column != 1 || row == 1;
                Assert.Equal(expected, field.Map.IsTraversable(new GridCell(column, row)));
            }
        }
    }

    [Fact]
    public void WoodlandCanBeReplayedAndKeepsInteriorStartsClear()
    {
        var starts = new[] { new GridCell(1, 1), new GridCell(14, 4) };
        var first = ScenarioMap.Generate(20, 12, FieldLayout.SeededWoodland, 42, starts);
        var replay = ScenarioMap.Generate(20, 12, FieldLayout.SeededWoodland, 42, starts);

        Assert.NotEmpty(first.Trees);
        Assert.True(first.Trees.SetEquals(replay.Trees));
        Assert.All(starts, start => Assert.True(first.Map.IsTraversable(start)));
        Assert.All(first.Trees, tree => Assert.False(first.Map.IsTraversable(tree)));
        Assert.Equal(240 - first.Trees.Count, first.Map.TraversableCellCount);
    }

    [Theory]
    [InlineData(FieldLayout.SeededPassage)]
    [InlineData(FieldLayout.SeededWoodland)]
    public void GeneratedFieldsAreReachableFromOneStart(FieldLayout layout)
    {
        var starts = new[] { new GridCell(0, 0) };

        foreach (int seed in new[] { -1, 0, 42, 137, 2026, 9001 })
        {
            var field = ScenarioMap.Generate(20, 12, layout, seed, starts);
            var route = Assert.Single(ObstacleCoveragePlanner.Plan(field.Map, starts));

            Assert.True(field.Map.TraversableCells().ToHashSet().SetEquals(route));
            Assert.Equal(2 * field.Map.TraversableCellCount - 1, route.Length);
        }
    }
}
