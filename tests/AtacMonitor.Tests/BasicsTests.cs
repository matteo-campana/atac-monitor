// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Text;
using AtacMonitor.Geo;
using AtacMonitor.Gtfs;
using AtacMonitor.Time;

namespace AtacMonitor.Tests;

public class RomeClockTests
{
    [Theory]
    [InlineData(2026, 4, 5)]
    [InlineData(2027, 3, 28)]
    [InlineData(2028, 4, 16)]
    public void ComputesEaster(int year, int month, int day) =>
        Assert.Equal(new DateOnly(year, month, day), RomeClock.EasterSunday(year));

    [Theory]
    [InlineData("2026-12-07", DayType.Feriale)]   // lunedì
    [InlineData("2026-12-08", DayType.Festivo)]   // Immacolata, martedì
    [InlineData("2026-12-12", DayType.Sabato)]
    [InlineData("2026-12-13", DayType.Festivo)]   // domenica
    [InlineData("2027-03-29", DayType.Festivo)]   // Pasquetta
    [InlineData("2027-06-29", DayType.Festivo)]   // Santi Pietro e Paolo
    public void ClassifiesDays(string date, DayType expected) =>
        Assert.Equal(expected, RomeClock.GetDayType(DateOnly.Parse(date)));

    [Fact]
    public void ServiceTimeHandlesTimesPastMidnight()
    {
        var t = RomeClock.ServiceTime(new DateOnly(2026, 12, 7), 25 * 3600 + 10 * 60);
        Assert.Equal(new DateTime(2026, 12, 8, 1, 10, 0), RomeClock.ToLocal(t));
    }
}

public class CsvReaderTests
{
    [Fact]
    public void HandlesQuotesCommasAndEmptyFields()
    {
        var csv = "﻿a,b,c,d\n1,\"x, y\",\"he said \"\"ciao\"\"\",\n\n2,,3,4\n";
        using var reader = new CsvReader(new MemoryStream(Encoding.UTF8.GetBytes(csv)));
        Assert.True(reader.HasColumn("a"));
        Assert.True(reader.Read());
        Assert.Equal("1", reader["a"]);
        Assert.Equal("x, y", reader["b"]);
        Assert.Equal("he said \"ciao\"", reader["c"]);
        Assert.Equal("", reader["d"]);
        Assert.True(reader.Read());
        Assert.Equal("", reader["b"]);
        Assert.Equal("4", reader["d"]);
        Assert.False(reader.Read());
        Assert.Equal("", reader["missing"]);
    }
}

public class GeoTests
{
    [Fact]
    public void HaversineMatchesKnownDistance()
    {
        // Colosseo → Piazza San Pietro: circa 3,2 km
        var d = GeoMath.Haversine(41.8902, 12.4922, 41.9022, 12.4568);
        Assert.InRange(d, 3100, 3300);
    }

    [Fact]
    public void ShapeProjectionAndInterpolation()
    {
        var shape = TestGtfs.Data.Shapes.Single(s => s.Id == "SH10");
        var (along, offset) = shape.Project(TestGtfs.LatAt(450), TestGtfs.BaseLon + 0.0001);
        Assert.InRange(along, 440, 460);
        Assert.InRange(offset, 5, 12);
        var (lat, _) = shape.PointAt(250);
        Assert.InRange(lat, TestGtfs.LatAt(245), TestGtfs.LatAt(255));
        Assert.InRange(shape.BearingAt(500), 0, 1); // verso nord
    }
}
