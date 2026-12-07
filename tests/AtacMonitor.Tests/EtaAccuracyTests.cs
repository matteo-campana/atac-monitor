// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using AtacMonitor.Data;
using AtacMonitor.Eta;
using AtacMonitor.Gtfs;
using AtacMonitor.Realtime;

namespace AtacMonitor.Tests;

public class EtaAccuracyTests
{
    // Lunedì 7 dicembre 2026, 08:00 a Roma
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 7, 0, 0, TimeSpan.Zero);

    private static GtfsData Gtfs => TestGtfs.Data;
    private static Pattern Line10 => Gtfs.Patterns[Gtfs.PatternsByRoute[Gtfs.RouteIndex["10"]][0]];
    private static int Stop(string id) => Gtfs.StopIndex[id];

    private static EtaPrediction Prediction(DateTimeOffset at, double eta, double low, double high, string trip = "T1", string stop = "S2", bool live = true) =>
        new(trip, Stop(stop), "10", at, eta, low, high, live);

    private static StopPassage Passage(DateTimeOffset time, string trip = "T1", string stop = "S2", bool reliable = true) =>
        new(Stop(stop), Line10.RouteIdx, Line10.Index, Line10.Direction, trip, "L1", time, reliable);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(119, 0)]
    [InlineData(120, 1)]
    [InlineData(599, 2)]
    [InlineData(1799, 5)]
    [InlineData(5000, 6)]
    public void BucketsByHorizon(double eta, int bucket) => Assert.Equal(bucket, EtaAccuracyTracker.Bucket(eta));

    [Fact]
    public void KeepsOnlyTheFirstPredictionPerHorizonBucket()
    {
        var tracker = new EtaAccuracyTracker();
        tracker.Record([Prediction(T0, 400, 300, 500)]);
        tracker.Record([Prediction(T0.AddSeconds(30), 370, 280, 460)]); // stessa fascia 5–10 min: ignorata
        tracker.Record([Prediction(T0.AddSeconds(250), 150, 100, 200)]); // fascia 2–5 min

        // Partenza dalla fermata intermedia 420 s dopo T0: arrivo stimato = partenza − sosta (20 s) = 400 s.
        var results = tracker.Resolve(Gtfs, [Passage(T0.AddSeconds(420))], T0.AddSeconds(420));

        Assert.Equal(2, results.Count);
        var first = results.Single(r => r.HorizonSec == 400);
        Assert.Equal(0, first.ErrorSec, 0.01);
        Assert.True(first.InInterval);
        var second = results.Single(r => r.HorizonSec == 150);
        Assert.Equal(0, second.ErrorSec, 0.01); // 250 + 150 = 400
        Assert.Equal("S2", first.StopId);
        Assert.Equal(8, first.Hour);
        Assert.Equal(0, tracker.PendingCount);
    }

    [Fact]
    public void LateBusGivesPositiveErrorAndCanFallOutsideTheInterval()
    {
        var tracker = new EtaAccuracyTracker();
        tracker.Record([Prediction(T0, 300, 240, 360)]);

        var r = Assert.Single(tracker.Resolve(Gtfs, [Passage(T0.AddSeconds(520))], T0.AddSeconds(520)));

        Assert.Equal(200, r.ErrorSec, 0.01); // arrivo a 500 s invece di 300
        Assert.False(r.InInterval);
    }

    [Fact]
    public void ToleranceCoversMinuteRounding()
    {
        var tracker = new EtaAccuracyTracker();
        tracker.Record([Prediction(T0, 300, 240, 360)]);

        // Arrivo a 385 s: 25 s oltre il limite alto, entro la tolleranza di 30 s.
        var r = Assert.Single(tracker.Resolve(Gtfs, [Passage(T0.AddSeconds(405))], T0.AddSeconds(405)));
        Assert.True(r.InInterval);
    }

    [Fact]
    public void FinalStopPassageIsTheArrival()
    {
        var tracker = new EtaAccuracyTracker();
        tracker.Record([Prediction(T0, 600, 500, 700, stop: "S3")]);

        var r = Assert.Single(tracker.Resolve(Gtfs, [Passage(T0.AddSeconds(600), stop: "S3")], T0.AddSeconds(600)));
        Assert.Equal(0, r.ErrorSec, 0.01); // al capolinea non si toglie la sosta
    }

    [Fact]
    public void IgnoresOtherTripsAndStops()
    {
        var tracker = new EtaAccuracyTracker();
        tracker.Record([Prediction(T0, 300, 240, 360)]);

        Assert.Empty(tracker.Resolve(Gtfs, [Passage(T0.AddSeconds(300), trip: "T2"), Passage(T0.AddSeconds(300), stop: "S1")], T0.AddSeconds(300)));
        Assert.Equal(1, tracker.PendingCount);
    }

    [Fact]
    public void UnreliablePassagesAndMissedBusesAreDiscarded()
    {
        var tracker = new EtaAccuracyTracker();
        tracker.Record([Prediction(T0, 300, 240, 360), Prediction(T0, 300, 240, 360, trip: "T2")]);

        Assert.Empty(tracker.Resolve(Gtfs, [Passage(T0.AddSeconds(320), reliable: false)], T0.AddSeconds(320)));
        Assert.Equal(1, tracker.Unreliable);

        // T2 non passa mai: dopo il limite alto + 45 minuti la stima si scarta.
        Assert.Empty(tracker.Resolve(Gtfs, [], T0.AddMinutes(40)));
        Assert.Equal(1, tracker.PendingCount);
        Assert.Empty(tracker.Resolve(Gtfs, [], T0.AddMinutes(52)));
        Assert.Equal(0, tracker.PendingCount);
        Assert.Equal(1, tracker.Expired);
    }

    private static EtaEvaluation Eval(string route, int horizon, float error, bool inInterval, bool live = true, byte hour = 8) => new()
    {
        RouteId = route,
        StopId = "S1",
        HorizonSec = horizon,
        ErrorSec = error,
        InInterval = inInterval,
        Live = live,
        Hour = hour,
    };

    [Fact]
    public void ReportAggregatesByHorizonKindRouteAndHour()
    {
        var rows = new List<EtaEvaluation>
        {
            Eval("10", 60, 30, true), Eval("10", 90, -50, true), Eval("10", 100, 10, false),
            Eval("10", 700, 120, false, live: false, hour: 18),
        };
        for (var i = 0; i < AccuracyReportBuilder.MinPerRoute; i++) rows.Add(Eval("C1", 400, 60, true));

        var report = AccuracyReportBuilder.Build(7, rows, id => id == "10" ? "10" : "C1");

        Assert.Equal(14, report.Total);
        var first = report.ByHorizon[0];
        Assert.Equal("0–2 min", first.Label);
        Assert.Equal(3, first.Count);
        Assert.Equal(30, first.MedianAbsSec);
        Assert.Equal(30, first.MeanAbsSec);
        Assert.Equal(-3, first.BiasSec); // (30 − 50 + 10) / 3
        Assert.Equal(66.7, first.InIntervalPct);
        Assert.Equal(["0–2 min", "5–10 min", "10–15 min"], report.ByHorizon.Select(r => r.Label));
        Assert.Equal(["Bus in viaggio", "Da orario (non ancora partito)"], report.ByKind.Select(r => r.Label));
        Assert.Equal(["C1"], report.ByRoute.Select(r => r.Label)); // la 10 ha troppe poche stime
        Assert.Equal(["Mattina (6–10)", "Sera (16–20)"], report.ByHour.Select(r => r.Label));
    }

    [Fact]
    public void ReportOfNothingIsEmpty()
    {
        var report = AccuracyReportBuilder.Build(7, [], id => id);
        Assert.Equal(0, report.Total);
        Assert.Empty(report.ByHorizon);
    }

    [Fact]
    public void HorizonLabels()
    {
        Assert.Equal("2–5 min", AccuracyReportBuilder.HorizonLabel(1));
        Assert.Equal("oltre 30 min", AccuracyReportBuilder.HorizonLabel(6));
    }
}
