// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using AtacMonitor.Api;
using AtacMonitor.Realtime;
using TransitRealtime;

namespace AtacMonitor.Tests;

public class ServiceAlertsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 7, 0, 0, TimeSpan.Zero);

    private static TranslatedString Text(params (string? Lang, string Text)[] items)
    {
        var s = new TranslatedString();
        foreach (var (lang, text) in items)
        {
            var t = new TranslatedString.Types.Translation { Text = text };
            if (lang is not null) t.Language = lang;
            s.Translation.Add(t);
        }
        return s;
    }

    private static TimeRange Range(DateTimeOffset? start, DateTimeOffset? end)
    {
        var r = new TimeRange();
        if (start is { } s) r.Start = (ulong)s.ToUnixTimeSeconds();
        if (end is { } e) r.End = (ulong)e.ToUnixTimeSeconds();
        return r;
    }

    private static FeedEntity Entity(string id, Alert alert) => new() { Id = id, Alert = alert };

    private static Alert Alert(string header, params EntitySelector[] entities)
    {
        var alert = new Alert { HeaderText = Text(("it", header)) };
        alert.InformedEntity.Add(entities);
        return alert;
    }

    private static ServiceAlert ParseOne(Alert alert)
    {
        var feed = new FeedMessage { Header = new FeedHeader { GtfsRealtimeVersion = "2.0" } };
        feed.Entity.Add(Entity("A1", alert));
        return Assert.Single(ServiceAlertParser.Parse(feed));
    }

    [Fact]
    public void ParsesTextsCauseEffectAndEntities()
    {
        var alert = Alert("Deviazione linea 10", new EntitySelector { RouteId = "10" }, new EntitySelector { StopId = "S2" },
            new EntitySelector { Trip = new TripDescriptor { RouteId = "C1" } });
        alert.DescriptionText = Text(("en", "Detour"), ("it", "La linea devia per lavori"));
        alert.Cause = TransitRealtime.Alert.Types.Cause.Construction;
        alert.Effect = TransitRealtime.Alert.Types.Effect.Detour;

        var a = ParseOne(alert);

        Assert.Equal("A1", a.Id);
        Assert.Equal("Deviazione linea 10", a.Header);
        Assert.Equal("La linea devia per lavori", a.Description);
        Assert.Equal(("Construction", "Detour"), (a.Cause, a.Effect));
        Assert.Equal(["10", "C1"], a.RouteIds.Order());
        Assert.Equal(["S2"], a.StopIds);
        Assert.False(a.NetworkWide);
    }

    [Fact]
    public void AgencyOnlyAlertCoversTheWholeNetwork()
    {
        var a = ParseOne(Alert("Sciopero di 24 ore", new EntitySelector { AgencyId = "OP1" }));
        Assert.True(a.NetworkWide);
    }

    [Fact]
    public void PicksItalianThenUntaggedThenFirst()
    {
        Assert.Equal("Ciao", ServiceAlertParser.Text(Text(("en", "Hello"), ("it-IT", "Ciao"))));
        Assert.Equal("Senza lingua", ServiceAlertParser.Text(Text(("en", "Hello"), (null, "Senza lingua"))));
        Assert.Equal("Hello", ServiceAlertParser.Text(Text(("en", "Hello"), ("fr", "Bonjour"))));
        Assert.Null(ServiceAlertParser.Text(Text(("it", "  "))));
    }

    [Fact]
    public void SkipsAlertsWithoutText()
    {
        var feed = new FeedMessage { Header = new FeedHeader { GtfsRealtimeVersion = "2.0" } };
        feed.Entity.Add(Entity("A1", new Alert()));
        Assert.Empty(ServiceAlertParser.Parse(feed));
    }

    [Fact]
    public void ImpactPeriodsDecideVisibilityAndUpcoming()
    {
        var alert = Alert("Sciopero domani", new EntitySelector { AgencyId = "OP1" });
        alert.ImpactPeriod.Add(Range(Now.AddHours(20), Now.AddHours(44)));
        var a = ParseOne(alert);

        Assert.True(a.IsVisible(Now)); // annunciato entro 48 ore
        Assert.Equal(Now.AddHours(20), a.UpcomingStart(Now));
        Assert.True(a.IsVisible(Now.AddHours(30)));
        Assert.Null(a.UpcomingStart(Now.AddHours(30)));
        Assert.Equal(Now.AddHours(44), a.CurrentEnd(Now.AddHours(30)));
        Assert.False(a.IsVisible(Now.AddHours(45))); // finito
        Assert.False(a.IsVisible(Now.AddHours(-40))); // troppo in anticipo
    }

    [Fact]
    public void LegacyActivePeriodIsUsedWhenImpactPeriodIsMissing()
    {
        var alert = Alert("Lavori", new EntitySelector { RouteId = "10" });
#pragma warning disable CS0612
        alert.ActivePeriod.Add(Range(Now.AddHours(-1), Now.AddHours(1)));
#pragma warning restore CS0612
        var a = ParseOne(alert);

        Assert.True(a.IsVisible(Now));
        Assert.False(a.IsVisible(Now.AddHours(2)));
    }

    [Fact]
    public void CommunicationPeriodOverridesImpactForVisibility()
    {
        var alert = Alert("Nuovo orario", new EntitySelector { RouteId = "10" });
        alert.CommunicationPeriod.Add(Range(Now.AddDays(-5), Now.AddDays(5)));
        alert.ImpactPeriod.Add(Range(Now.AddDays(4), null));
        var a = ParseOne(alert);

        Assert.True(a.IsVisible(Now)); // annunciato con 4 giorni di anticipo
        Assert.False(a.IsVisible(Now.AddDays(6)));
    }

    private static ServiceAlert Simple(string id, IEnumerable<string> routes, IEnumerable<string> stops, bool networkWide = false) =>
        new(id, id, null, null, "UnknownCause", "UnknownEffect", "UnknownSeverity", [], [],
            routes.ToHashSet(), stops.ToHashSet(), networkWide);

    [Fact]
    public void SelectsNetworkFollowedRouteAndSelectedStopAlerts()
    {
        var gtfs = TestGtfs.Data;
        var followed = new HashSet<int> { gtfs.RouteIndex["10"] };
        var alerts = new List<ServiceAlert>
        {
            Simple("rete", [], [], networkWide: true),
            Simple("linea10", ["10"], ["S2"]),
            Simple("lineaC1", ["C1"], ["S0"]), // altra linea, anche se passa da una fermata della 10
            Simple("fermataL1", [], ["L1"]), // fermata non servita dalla 10
            Simple("fermataS1", [], ["S1"]), // fermata servita dalla 10
        };

        var selected = LiveBuilder.SelectAlerts(gtfs, alerts, followed, stopIdx: null, Now);
        Assert.Equal(["rete", "linea10", "fermataS1"], selected.Select(a => a.Id));
        var line10 = selected.Single(a => a.Id == "linea10");
        Assert.Equal(["10"], line10.Lines);
        Assert.Equal("S2", Assert.Single(line10.Stops).Id);

        // La fermata scelta conta anche se è di un'altra linea.
        var atL1 = LiveBuilder.SelectAlerts(gtfs, alerts, followed, gtfs.StopIndex["L1"], Now);
        Assert.Contains(atL1, a => a.Id == "fermataL1");
        Assert.DoesNotContain(atL1, a => a.Id == "lineaC1" && a.Stops.Count == 0);
    }

    [Fact]
    public void UpcomingAlertsComeAfterCurrentOnes()
    {
        var gtfs = TestGtfs.Data;
        var later = new ServiceAlert("dopo", "dopo", null, null, "Strike", "NoService", "Severe", [],
            [new AlertPeriod(Now.AddHours(10), Now.AddHours(34))], new HashSet<string>(), new HashSet<string>(), true);
        var current = Simple("ora", ["10"], []);

        var selected = LiveBuilder.SelectAlerts(gtfs, [later, current], [gtfs.RouteIndex["10"]], null, Now);

        Assert.Equal(["ora", "dopo"], selected.Select(a => a.Id));
        Assert.True(selected[1].Upcoming);
        Assert.Equal(Now.AddHours(10), selected[1].Start);
        Assert.Equal(Now.AddHours(34), selected[1].End);
    }
}
