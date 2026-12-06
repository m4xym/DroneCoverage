namespace DroneCoverage.Core.Tests;

public class VoronoiPartitionTests
{
    [Fact]
    public void OppositeEdgeStartsSplitTheFieldIntoEqualHalves()
    {
        var starts = new[] { new GridCell(0, 0), new GridCell(9, 0) };
        var owners = VoronoiPartition.AssignOwners(starts);

        for (int row = 0; row < 10; row++)
        {
            for (int column = 0; column < 10; column++)
                Assert.Equal(column < 5 ? 0 : 1, owners[column, row]);
        }
    }

    [Fact]
    public void EquidistantCellsGoToTheFirstDrone()
    {
        var starts = new[] { new GridCell(2, 4), new GridCell(6, 4) };
        var owners = VoronoiPartition.AssignOwners(starts);

        Assert.Equal(0, owners[4, 4]);
        Assert.Equal(0, owners[4, 9]);
        Assert.Equal(1, owners[5, 4]);
    }

    [Fact]
    public void ThreeStartsProduceTheExpectedTerritorySizes()
    {
        var starts = new[]
        {
            new GridCell(0, 0),
            new GridCell(9, 0),
            new GridCell(0, 9)
        };

        var owners = VoronoiPartition.AssignOwners(starts);
        var counts = new int[starts.Length];

        foreach (int owner in owners)
            counts[owner]++;

        Assert.Equal(new[] { 25, 40, 35 }, counts);

        for (int i = 0; i < starts.Length; i++)
            Assert.Equal(i, owners[starts[i].Column, starts[i].Row]);
    }

    [Fact]
    public void DuplicateStartsAreRejected()
    {
        var start = new GridCell(3, 3);

        Assert.Throws<ArgumentException>(
            () => VoronoiPartition.AssignOwners(new[] { start, start }));
    }
}
