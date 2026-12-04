// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using AtacMonitor.Eta;
using AtacMonitor.Gtfs;
using AtacMonitor.Realtime;
using AtacMonitor.Time;
using TransitRealtime;

namespace AtacMonitor.Tests;

public class VehicleTrackerTests
{
    // Lunedì 7 dicembre 2026, 08:00 a Roma = 07:00 UTC
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 7, 0, 0, TimeSpan.Zero);

    internal static FeedMessage Feed(DateTimeOffset at, params (string Vehicle, string Trip, double Meters, uint? Seq)[] vehicles)
    {
        var feed = new FeedMessage { Header = new FeedHeader { GtfsRealtimeVersion = "2.0", Timestamp = (ulong)at.ToUnixTimeSeconds() } };
        foreach (var (vehicle, trip, meters, seq) in vehicles)
        {
            var vp = new VehiclePosition
            {
                Trip = new TripDescriptor { TripId = trip, StartDate = "20261207", StartTime = "08:00:00" },
                Position = new Position { Latitude = (float)TestGtfs.LatAt(meters), Longitude = (float)TestGtfs.BaseLon },
                Timestamp = (ulong)at.ToUnixTimeSeconds(),
                Vehicle = new VehicleDescriptor { Id = vehicle, Label = "L" + vehicle },
            };
            if (seq is { } s) vp.CurrentStopSequence = s;
            feed.Entity.Add(new FeedEntity { Id = vehicle, Vehicle = vp });
        }
        return feed;
    }

    [Fact]
    public void DetectsPassagesAndMeasuresSegments()
    {
        var gtfs = TestGtfs.Data;
        var tracker = new VehicleTracker();

        var u1 = tracker.Process(Feed(T0, ("V1", "T1", 100, 2u)), gtfs, T0);
        Assert.Empty(u1.Passages); // la prima posizione non genera passaggi

        var u2 = tracker.Process(Feed(T0.AddSeconds(60), ("V1", "T1", 400, 3u)), gtfs, T0.AddSeconds(60));
        var p1 = Assert.Single(u2.Passages);
        Assert.Equal("S1", gtfs.Stops[p1.StopIdx].Id);
        Assert.InRange((p1.Time - T0).TotalSeconds, 48, 54);
        Assert.Empty(u2.Samples); // il passaggio precedente non era misurato

        var u3 = tracker.Process(Feed(T0.AddSeconds(120), ("V1", "T1", 700, 4u)), gtfs, T0.AddSeconds(120));
        Assert.Equal("S2", gtfs.Stops[Assert.Single(u3.Passages).StopIdx].Id);
        var sample = Assert.Single(u3.Samples);
        Assert.Equal(("S1", "S2", "10"), (sample.FromStopId, sample.ToStopId, sample.RouteId));
        Assert.Equal(DayType.Feriale, sample.DayType);
        Assert.Equal(8, sample.Hour);
        Assert.InRange(sample.Seconds, 63, 70);
    }

    [Fact]
    public void IgnoresBackwardJitterAndForgetsVanishedVehicles()
    {
        var gtfs = TestGtfs.Data;
        var tracker = new VehicleTracker();
        tracker.Process(Feed(T0, ("V1", "T1", 500, 3u)), gtfs, T0);
        tracker.Process(Feed(T0.AddSeconds(30), ("V1", "T1", 480, 3u)), gtfs, T0.AddSeconds(30));
        Assert.InRange(tracker.Snapshot().Single().Along, 495, 505);

        tracker.Process(Feed(T0.AddMinutes(5)), gtfs, T0.AddMinutes(5));
        Assert.Empty(tracker.Snapshot());
    }

    [Fact]
    public void NewTripResetsState()
    {
        var gtfs = TestGtfs.Data;
        var tracker = new VehicleTracker();
        tracker.Process(Feed(T0, ("V1", "T1", 990, 4u)), gtfs, T0);
        tracker.Process(Feed(T0.AddSeconds(30), ("V1", "T2", 10, 1u)), gtfs, T0.AddSeconds(30));
        var v = tracker.Snapshot().Single();
        Assert.Equal("T2", v.TripId);
        Assert.InRange(v.Along, 0, 20);
    }
}

public class EtaTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 7, 0, 0, TimeSpan.Zero); // lunedì 8:00 a Roma

    private static (GtfsData Gtfs, Pattern Pattern) Line10()
    {
        var gtfs = TestGtfs.Data;
        return (gtfs, gtfs.Patterns.Single(p => gtfs.Routes[p.RouteIdx].Id == "10"));
    }

    private static VehicleState Vehicle(GtfsData gtfs, double along, DateTimeOffset at)
    {
        var tripIdx = gtfs.TripIndex["T1"];
        var trip = gtfs.Trips[tripIdx];
        var v = new VehicleState
        {
            VehicleId = "V1",
            Label = "1",
            TripId = "T1",
            TripIdx = tripIdx,
            PatternIdx = trip.PatternIdx,
            RouteIdx = gtfs.Patterns[trip.PatternIdx].RouteIdx,
            Direction = 0,
        };
        v.Along = along;
        v.Timestamp = at;
        v.Track.Add((at, along));
        return v;
    }

    [Fact]
    public void UsesScheduleWhenNoHistory()
    {
        var (gtfs, pattern) = Line10();
        var eta = new EtaCalculator(new TravelTimeModel());
        // Partito da S0 (25 m): restano 308/333 del primo tratto (70 s), poi 95 e 130 s, meno la sosta finale (20 s).
        var expected = 70 * 308 / 333d + 95 + 130 - 20;
        var result = eta.ForVehicle(gtfs, Vehicle(gtfs, 25, T0), 3, T0)!.Value;
        Assert.InRange(result.Seconds, expected - 3, expected + 3);
        Assert.True(result.Low < result.Seconds && result.High > result.Seconds);
        Assert.Equal(3, result.StopsAway);

        // Con una posizione vecchia di 30 s, l'arrivo è 30 s prima.
        var later = eta.ForVehicle(gtfs, Vehicle(gtfs, 25, T0), 3, T0.AddSeconds(30))!.Value;
        Assert.InRange(result.Seconds - later.Seconds, 29, 31);
    }

    [Fact]
    public void HistoryOutweighsScheduleAsItGrows()
    {
        var (gtfs, pattern) = Line10();
        var model = new TravelTimeModel();
        var baseline = new EtaCalculator(model).ForVehicle(gtfs, Vehicle(gtfs, 25, T0), 3, T0)!.Value.Seconds;
        for (var i = 0; i < 12; i++) model.Add("S1", "S2", DayType.Feriale, 8, 200);
        var withHistory = new EtaCalculator(model).ForVehicle(gtfs, Vehicle(gtfs, 25, T0), 3, T0)!.Value.Seconds;
        // tratto S1→S2: (12×200 + 4×95) / 16 = 173,75 s invece di 95
        Assert.InRange(withHistory - baseline, 75, 82);

        var est = model.Estimate(gtfs, pattern, 1, DayType.Feriale, 8);
        Assert.Equal(12, est.Samples);
        // Le ore vicine vengono usate se l'ora richiesta ha poche misure.
        Assert.Equal(12, model.Estimate(gtfs, pattern, 1, DayType.Feriale, 9).Samples);
        Assert.Equal(0, model.Estimate(gtfs, pattern, 1, DayType.Feriale, 12).Samples);
    }

    [Fact]
    public void SlowVehicleGetsLaterEstimate()
    {
        var (gtfs, _) = Line10();
        var eta = new EtaCalculator(new TravelTimeModel());
        var normal = eta.ForVehicle(gtfs, Vehicle(gtfs, 340, T0), 3, T0)!.Value;

        // Negli ultimi 5 minuti ha percorso solo 40 m del secondo tratto: è nel traffico.
        var slow = Vehicle(gtfs, 380, T0);
        slow.Track.Clear();
        slow.Track.Add((T0.AddMinutes(-5), 340));
        slow.Track.Add((T0, 380));
        var slowed = eta.ForVehicle(gtfs, slow, 3, T0)!.Value;
        Assert.True(slowed.Pace > 1.3, $"pace {slowed.Pace}");
        Assert.True(slowed.Seconds > normal.Seconds, $"{slowed.Seconds} vs {normal.Seconds}");
    }

    [Fact]
    public void NoEstimateOncePassed()
    {
        var (gtfs, _) = Line10();
        var eta = new EtaCalculator(new TravelTimeModel());
        Assert.Null(eta.ForVehicle(gtfs, Vehicle(gtfs, 700, T0), 2, T0));
    }

    [Fact]
    public void ScheduledTripAddsWaitAtTerminal()
    {
        var (gtfs, pattern) = Line10();
        var eta = new EtaCalculator(new TravelTimeModel());
        var result = eta.ForScheduledTrip(gtfs, pattern, T0.AddMinutes(5), 2, T0);
        Assert.InRange(result.Seconds, 300 + 70 + 95 - 20 - 2, 300 + 70 + 95 - 20 + 2);
    }

    [Fact]
    public void TargetIndexPicksOccurrenceAhead()
    {
        var gtfs = TestGtfs.Data;
        var loop = gtfs.Patterns.Single(p => gtfs.Routes[p.RouteIdx].Id == "C1");
        var s0 = gtfs.StopIndex["S0"];
        Assert.Equal(0, EtaCalculator.TargetIndex(loop, s0, 0));
        Assert.Equal(2, EtaCalculator.TargetIndex(loop, s0, 200));
    }
}
