using DroneCoverage.Core;

namespace DroneCoverage.Core.Tests.Survey;

public class SurveyObservationsTests
{
    [Fact]
    public void EachObserverGetsCreditOnceIncludingAfterATileIsShared()
    {
        var map = new GridMap(4, 1, [new GridCell(3, 0)]);
        var kinds = new[,] { { SurveyGround.Open }, { SurveyGround.Open },
            { SurveyGround.Gorge }, { SurveyGround.Mountain } };
        var stats = new SurveyObservations(map, kinds);
        foreach (int drone in new[] { 0, 1, 63, 63 })
            stats.Scan(drone, -18, 0, -18, 0, 7.5f);

        // Reach the corners of the first cell, and several tiles in its neighbor.
        Assert.InRange(stats.Observed, 65, 80);
        Assert.Equal(stats.Observed, stats.Shared);
        Assert.Equal(192, stats.Eligible);
        foreach (int drone in new[] { 0, 1, 63 })
        {
            Assert.Equal(stats.Observed, stats.ObservedTiles(drone));
            Assert.Equal(100.0 * stats.Observed / 128, stats.Percent(drone, SurveyGround.Open));
            Assert.Equal(0, stats.Percent(drone, SurveyGround.Gorge));
            Assert.Null(stats.Percent(drone, SurveyGround.Mountain));
        }
    }

    [Fact]
    public void SweptSensorTouchesBuildingBetweenEndpoints()
    {
        var stats = new SurveyObservations(new GridMap(2, 1), new SurveyGround[2, 1]);
        stats.AddBuilding(0, 4, 2, 2);
        stats.AddBuilding(0, 4.01f, 2, 2);
        stats.Scan(0, -6, 0, -6, 0, 3);
        Assert.Equal(0, stats.BuildingCount(0));
        stats.Scan(0, -6, 0, 6, 0, 3);
        stats.Scan(0, 6, 0, -6, 0, 3);
        stats.Scan(1, -6, 0, 6, 0, 3);
        Assert.Equal(1, stats.BuildingCount(0));
        Assert.Equal(1, stats.BuildingCount(1));
        Assert.Equal(1, stats.ObservedBuildings);
    }
}
