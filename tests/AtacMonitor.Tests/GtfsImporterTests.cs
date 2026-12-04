// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using AtacMonitor.Gtfs;
using AtacMonitor.Time;

namespace AtacMonitor.Tests;

public class GtfsImporterTests
{
    private static GtfsData Data => TestGtfs.Data;

    [Fact]
    public void KeepsOnlyBusAndTramRoutes()
    {
        Assert.Equal(["10", "C1"], Data.Routes.Select(r => r.ShortName).Order());
        Assert.DoesNotContain("M1", Data.TripIndex.Keys);
    }

    [Fact]
    public void GroupsTripsIntoPatternsSortedByStart()
    {
        var pattern = Data.Patterns.Single(p => Data.Routes[p.RouteIdx].Id == "10");
        Assert.Equal(["S0", "S1", "S2", "S3"], pattern.Stops.Select(s => Data.Stops[s].Id));
        var starts = pattern.Trips.Select(t => Data.Trips[t].StartSec).ToArray();
        Assert.Equal([8 * 3600, 8 * 3600 + 20 * 60, 25 * 3600 + 10 * 60], starts);
        Assert.Equal("Capolinea Nord", pattern.Headsign);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StopDistancesMatchGeometry(bool withShapeDist)
    {
        var data = withShapeDist ? Data : TestGtfs.Import(TestGtfs.Build(withShapeDist: false));
        var pattern = data.Patterns.Single(p => data.Routes[p.RouteIdx].Id == "10");
        double[] expected = [0, 333, 666, 1000];
        for (var i = 0; i < expected.Length; i++)
            Assert.InRange(pattern.StopDist[i], expected[i] - 15, expected[i] + 15);
    }

    [Fact]
    public void LoopPatternPlacesRepeatedStopAtStartAndEnd()
    {
        var loop = Data.Patterns.Single(p => Data.Routes[p.RouteIdx].Id == "C1");
        var shape = Data.Shapes[loop.ShapeIdx];
        Assert.Equal(loop.Stops[0], loop.Stops[2]);
        Assert.InRange(loop.StopDist[0], 0, 5);
        Assert.InRange(loop.StopDist[1], 300, 360); // ~0,004° di longitudine a est
        Assert.InRange(loop.StopDist[2], shape.Length - 40, shape.Length); // il ritorno, non la partenza
    }

    [Fact]
    public void ScheduledSegmentsAverageByDayTypeAndHour()
    {
        var pattern = Data.Patterns.Single(p => Data.Routes[p.RouteIdx].Id == "10");
        var feriale8 = pattern.ScheduledSegments[Pattern.ScheduleKey(DayType.Feriale, 8)];
        Assert.Equal([70f, 95f, 130f], feriale8); // medie di T1 e T2
        // T3 parte alle 25:10 = 1:10 del giorno dopo; il servizio è festivo
        var festivo1 = pattern.ScheduledSegments[Pattern.ScheduleKey(DayType.Festivo, 1)];
        Assert.Equal([60f, 60f, 60f], festivo1);
    }

    [Fact]
    public void ServicesHaveDominantDayType()
    {
        Assert.Equal(DayType.Feriale, Data.Services.Single(s => s.Id == "FER").DayType);
        Assert.Equal(DayType.Festivo, Data.Services.Single(s => s.Id == "FES").DayType);
        var fer = Data.Services.ToList().FindIndex(s => s.Id == "FER");
        Assert.True(Data.IsServiceActive(fer, new DateOnly(2026, 12, 7)));
        Assert.False(Data.IsServiceActive(fer, new DateOnly(2026, 12, 8)));
    }

    [Fact]
    public void NamesAreTidied()
    {
        Assert.Equal("Termini (MA-MB-FS)", Data.Stops[Data.StopIndex["S0"]].Name);
        Assert.Equal("P.za di Porta Maggiore", Data.Stops[Data.StopIndex["S1"]].Name);
        Assert.Equal("Via Nazionale, 10", Data.Stops[Data.StopIndex["S2"]].Name);
    }

    [Fact]
    public void SerializerRoundTrips()
    {
        var path = Path.GetTempFileName();
        GtfsSerializer.Save(Data, path);
        var loaded = GtfsSerializer.Load(path);
        Assert.Equal(Data.Trips.Select(t => t.Id), loaded.Trips.Select(t => t.Id));
        Assert.Equal(Data.Patterns[0].StopDist, loaded.Patterns[0].StopDist);
        Assert.Equal(Data.Patterns[0].ScheduledSegments.Keys.Order(), loaded.Patterns[0].ScheduledSegments.Keys.Order());
        Assert.Equal(Data.RoutesByStop[Data.StopIndex["S0"]], loaded.RoutesByStop[loaded.StopIndex["S0"]]);
        File.Delete(path);
    }

    [Theory]
    [InlineData("08:05:30", 8 * 3600 + 5 * 60 + 30)]
    [InlineData("8:05:30", 8 * 3600 + 5 * 60 + 30)]
    [InlineData("25:10:00", 25 * 3600 + 10 * 60)]
    [InlineData("", -1)]
    public void ParsesGtfsTimes(string text, int expected) => Assert.Equal(expected, GtfsImporter.ParseTime(text));
}
