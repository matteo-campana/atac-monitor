// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using AtacMonitor.Eta;
using AtacMonitor.Gtfs;
using AtacMonitor.Realtime;
using AtacMonitor.Time;

namespace AtacMonitor.Api;

public sealed record LiveVehicle(
    string Id, string Label, string RouteId, string Line, string Kind, int Direction, string Headsign,
    double Lat, double Lon, double Bearing, int AgeSec, string? Occupancy, bool OffRoute, bool PassedStop, string? NextStop);

public sealed record LiveArrival(
    string RouteId, string Line, string Kind, int Direction, string Headsign, string? VehicleId, string? VehicleLabel,
    bool Live, int EtaSec, int LowSec, int HighSec, int StopsAway, int Meters, int? AgeSec, string? Departure, double Pace,
    string TripId);

public sealed record LivePassage(string RouteId, string Line, string Headsign, string VehicleLabel, int SecondsAgo);

public sealed record LiveStop(string Id, string Code, string Name, double Lat, double Lon);

/// <summary>Avviso di servizio che riguarda le linee seguite, la fermata scelta o tutta la rete.</summary>
public sealed record LiveAlert(
    string Id, string Header, string? Description, string? Url, string Cause, string Effect, string Severity,
    bool NetworkWide, IReadOnlyList<string> RouteIds, IReadOnlyList<string> Lines, IReadOnlyList<LiveStop> Stops,
    DateTimeOffset? Start, DateTimeOffset? End, bool Upcoming);

public sealed record LiveResponse(
    DateTimeOffset ServerTime, DateTimeOffset? FetchedAt, DateTimeOffset? FeedTime, DateTimeOffset? NextFetchAt, string? Error,
    LiveStop? Stop, IReadOnlyList<LiveVehicle> Vehicles, IReadOnlyList<LiveArrival> Arrivals, IReadOnlyList<LivePassage> Passed,
    IReadOnlyList<LiveAlert> Alerts);

/// <summary>Compone lo stato in tempo reale per un insieme di linee e una fermata.</summary>
public sealed class LiveBuilder(
    VehicleTracker tracker, RealtimeService realtime, EtaCalculator eta, ServiceAlertsService alerts, EtaAccuracyTracker accuracy)
{
    private const int MaxAlertStops = 20;

    private static readonly TimeSpan Horizon = TimeSpan.FromMinutes(90);
    private static readonly TimeSpan PassedWindow = TimeSpan.FromMinutes(30);
    private const int MaxPerDirection = 3;

    public LiveResponse Build(GtfsData gtfs, IReadOnlyCollection<string> routeIds, string? stopId, DateTimeOffset now)
    {
        var routes = routeIds.Where(gtfs.RouteIndex.ContainsKey).Select(id => gtfs.RouteIndex[id]).ToHashSet();
        int? stopIdx = stopId is not null && gtfs.StopIndex.TryGetValue(stopId, out var s) ? s : null;

        var vehicles = tracker.Snapshot().Where(v => routes.Contains(v.RouteIdx)).ToList();
        var liveVehicles = vehicles.Select(v => ToDto(gtfs, v, stopIdx, now)).ToList();

        var arrivals = new List<LiveArrival>();
        var passed = new List<LivePassage>();
        LiveStop? stop = null;
        if (stopIdx is { } target)
        {
            var st = gtfs.Stops[target];
            stop = new LiveStop(st.Id, st.Code, st.Name, st.Lat, st.Lon);
            arrivals = Arrivals(gtfs, vehicles, routes, target, now);
            // Le stime mostrate si confrontano poi con il passaggio reale (statistiche di accuratezza).
            accuracy.Record(arrivals.Select(a => new EtaPrediction(
                a.TripId, target, a.RouteId, now, a.EtaSec, a.LowSec, a.HighSec, a.Live)));
            passed = realtime.RecentPassages(target, now - PassedWindow)
                .Where(p => routes.Contains(p.RouteIdx))
                .GroupBy(p => p.TripId).Select(g => g.MaxBy(p => p.Time)!)
                .OrderByDescending(p => p.Time)
                .Take(8)
                .Select(p => new LivePassage(
                    gtfs.Routes[p.RouteIdx].Id, gtfs.Routes[p.RouteIdx].ShortName,
                    gtfs.Patterns[p.PatternIdx].Headsign, p.VehicleLabel, (int)Math.Max(0, (now - p.Time).TotalSeconds)))
                .ToList();
        }

        return new LiveResponse(now, realtime.LastFetch, realtime.FeedTimestamp, realtime.NextFetch, realtime.LastError,
            stop, liveVehicles, arrivals, passed, SelectAlerts(gtfs, alerts.Alerts, routes, stopIdx, now));
    }

    /// <summary>
    /// Avvisi da mostrare: quelli di tutta la rete, quelli sulle linee seguite e quelli sulla fermata scelta.
    /// Delle fermate coinvolte si restituiscono solo quelle servite dalle linee seguite (o la fermata scelta).
    /// </summary>
    public static List<LiveAlert> SelectAlerts(GtfsData gtfs, IReadOnlyList<ServiceAlert> all, HashSet<int> routes, int? stopIdx, DateTimeOffset now)
    {
        var result = new List<LiveAlert>();
        HashSet<int>? servedStops = null;
        foreach (var a in all)
        {
            if (!a.IsVisible(now)) continue;
            var routeIdx = a.RouteIds.Where(gtfs.RouteIndex.ContainsKey).Select(id => gtfs.RouteIndex[id]).Where(routes.Contains).ToList();
            var stopIdxs = a.StopIds.Where(gtfs.StopIndex.ContainsKey).Select(id => gtfs.StopIndex[id]).ToList();
            var onSelectedStop = stopIdx is { } sel && stopIdxs.Contains(sel);

            var relevantStops = new List<int>();
            if (stopIdxs.Count > 0)
            {
                servedStops ??= routes.SelectMany(r => gtfs.PatternsByRoute[r]).SelectMany(pi => gtfs.Patterns[pi].Stops).ToHashSet();
                relevantStops = stopIdxs.Where(s => servedStops.Contains(s) || s == stopIdx).Distinct().Take(MaxAlertStops).ToList();
            }
            // Un avviso legato solo ad altre linee non interessa, anche se cita fermate in comune.
            var onFollowedRoute = routeIdx.Count > 0;
            var onlyStops = a.RouteIds.Count == 0 && relevantStops.Count > 0;
            if (!a.NetworkWide && !onFollowedRoute && !onSelectedStop && !onlyStops) continue;

            var upcoming = a.UpcomingStart(now);
            result.Add(new LiveAlert(
                a.Id, a.Header, a.Description, a.Url, a.Cause, a.Effect, a.Severity, a.NetworkWide,
                routeIdx.Select(r => gtfs.Routes[r].Id).ToList(),
                routeIdx.Select(r => gtfs.Routes[r].ShortName).Distinct().OrderBy(x => x, NaturalComparer.Instance).ToList(),
                relevantStops.Select(s => gtfs.Stops[s]).Select(s => new LiveStop(s.Id, s.Code, s.Name, s.Lat, s.Lon)).ToList(),
                upcoming ?? a.ImpactPeriods.Where(p => p.Contains(now)).Select(p => p.Start).FirstOrDefault(),
                upcoming is null ? a.CurrentEnd(now) : a.ImpactPeriods.Where(p => p.Start == upcoming).Select(p => p.End).FirstOrDefault(),
                upcoming is not null));
        }
        return result
            .OrderBy(a => a.Upcoming)
            .ThenBy(a => a.Severity == "Severe" ? 0 : a.Severity == "Warning" ? 1 : 2)
            .ThenBy(a => a.NetworkWide ? 0 : 1)
            .ToList();
    }

    private List<LiveArrival> Arrivals(GtfsData gtfs, List<VehicleState> vehicles, HashSet<int> routes, int stopIdx, DateTimeOffset now)
    {
        var result = new List<LiveArrival>();
        var trackedTrips = vehicles.Select(v => v.TripId).ToHashSet();

        foreach (var v in vehicles)
        {
            var pattern = gtfs.Patterns[v.PatternIdx];
            var target = EtaCalculator.TargetIndex(pattern, stopIdx, v.Along);
            if (target < 0) continue;
            if (eta.ForVehicle(gtfs, v, target, now) is not { } e || e.Seconds > Horizon.TotalSeconds) continue;
            var route = gtfs.Routes[pattern.RouteIdx];
            result.Add(new LiveArrival(route.Id, route.ShortName, KindName(route.Kind), pattern.Direction,
                gtfs.Trips[v.TripIdx].Headsign, v.VehicleId, v.Label, true,
                (int)e.Seconds, (int)e.Low, (int)e.High, e.StopsAway, (int)e.Meters,
                (int)Math.Max(0, (now - v.Timestamp).TotalSeconds), null, Math.Round(e.Pace, 2), v.TripId));
        }

        // Corse non ancora partite (o senza posizione) secondo l'orario.
        var today = DateOnly.FromDateTime(RomeClock.ToLocal(now));
        var seen = new HashSet<(int Route, int Direction, int FirstStop, DateTimeOffset Departure)>(); // il GTFS a volte duplica le corse
        foreach (var r in routes)
        {
            foreach (var pi in gtfs.PatternsByRoute[r])
            {
                var pattern = gtfs.Patterns[pi];
                var target = pattern.IndexOfStop(stopIdx);
                if (target < 0) continue;
                foreach (var date in new[] { today.AddDays(-1), today })
                {
                    foreach (var ti in pattern.Trips)
                    {
                        var trip = gtfs.Trips[ti];
                        var departure = RomeClock.ServiceTime(date, trip.StartSec);
                        if (departure < now - TimeSpan.FromMinutes(1)) continue;
                        if (departure > now + Horizon) break; // corse ordinate per partenza
                        if (trackedTrips.Contains(trip.Id) || !gtfs.IsServiceActive(trip.ServiceIdx, date)) continue;
                        if (!seen.Add((r, pattern.Direction, pattern.Stops[0], departure))) continue;
                        var e = eta.ForScheduledTrip(gtfs, pattern, departure, target, now);
                        if (e.Seconds > Horizon.TotalSeconds) continue;
                        var route = gtfs.Routes[r];
                        result.Add(new LiveArrival(route.Id, route.ShortName, KindName(route.Kind), pattern.Direction,
                            trip.Headsign, null, null, false, (int)e.Seconds, (int)e.Low, (int)e.High, e.StopsAway, (int)e.Meters,
                            null, RomeClock.ToLocal(departure).ToString("HH:mm"), 1, trip.Id));
                    }
                }
            }
        }

        return result
            .OrderBy(a => a.EtaSec)
            .GroupBy(a => (a.RouteId, a.Direction))
            .SelectMany(g => g.Take(MaxPerDirection))
            .OrderBy(a => a.EtaSec)
            .Take(15)
            .ToList();
    }

    private static LiveVehicle ToDto(GtfsData gtfs, VehicleState v, int? stopIdx, DateTimeOffset now)
    {
        var pattern = gtfs.Patterns[v.PatternIdx];
        var route = gtfs.Routes[v.RouteIdx];

        var passed = false;
        if (stopIdx is { } s && EtaCalculator.TargetIndex(pattern, s, v.Along) < 0)
        {
            // Ha già superato la fermata, e da poco: lo si mostra in grigio.
            for (var i = pattern.Stops.Length - 1; i >= 0; i--)
            {
                if (pattern.Stops[i] != s) continue;
                passed = v.Along - pattern.StopDist[i] < 3000;
                break;
            }
        }

        string? next = null;
        for (var i = 0; i < pattern.Stops.Length; i++)
        {
            if (pattern.StopDist[i] + VehicleTracker.DepartureMargin > v.Along)
            {
                next = gtfs.Stops[pattern.Stops[i]].Name;
                break;
            }
        }

        return new LiveVehicle(v.VehicleId, v.Label, route.Id, route.ShortName, KindName(route.Kind), pattern.Direction,
            gtfs.Trips[v.TripIdx].Headsign, Math.Round(v.Lat, 6), Math.Round(v.Lon, 6), Math.Round(v.Bearing),
            (int)Math.Max(0, (now - v.Timestamp).TotalSeconds), v.Occupancy, v.OffRoute, passed, next);
    }

    public static string KindName(RouteKind kind) => kind == RouteKind.Tram ? "tram" : "bus";
}
