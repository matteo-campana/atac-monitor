// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using AtacMonitor.Geo;
using AtacMonitor.Gtfs;

namespace AtacMonitor.Api;

public sealed record RouteSummary(string Id, string Line, string Kind, string[] Headsigns);

public sealed record StopSummary(string Id, string Code, string Name, double Lat, double Lon, string[] Lines);

public sealed record DirectionDetail(int Direction, string Headsign, IReadOnlyList<StopSummary> Stops, double[][] Shape);

public sealed record RouteDetail(string Id, string Line, string Kind, IReadOnlyList<DirectionDetail> Directions);

public static class GtfsEndpoints
{
    public static void MapGtfsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api").RequireAuthorization();

        group.MapGet("/routes", (string? q, GtfsStore store) =>
        {
            var gtfs = Require(store);
            var query = (q ?? string.Empty).Trim();
            var matches = gtfs.Routes
                .Select((r, i) => (r, i))
                .Where(x => query.Length == 0 || x.r.ShortName.StartsWith(query, StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => !x.r.ShortName.Equals(query, StringComparison.OrdinalIgnoreCase))
                .ThenBy(x => x.r.ShortName, NaturalComparer.Instance)
                .Take(query.Length == 0 ? 500 : 25)
                .Select(x => Summary(gtfs, x.i));
            return Results.Ok(matches);
        });

        group.MapGet("/routes/{id}", (string id, GtfsStore store) =>
        {
            var gtfs = Require(store);
            return gtfs.RouteIndex.TryGetValue(id, out var r) ? Results.Ok(Detail(gtfs, r)) : Results.NotFound();
        });

        group.MapGet("/stops", (double minLat, double minLon, double maxLat, double maxLon, GtfsStore store) =>
        {
            var gtfs = Require(store);
            // Limite alla zona richiesta per non mandare migliaia di fermate a zoom bassi.
            if (maxLat - minLat > 0.08 || maxLon - minLon > 0.12) return Results.Ok(Array.Empty<StopSummary>());
            var stops = gtfs.StopsInBox(minLat, minLon, maxLat, maxLon)
                .Where(i => gtfs.Stops[i].Lat >= minLat && gtfs.Stops[i].Lat <= maxLat && gtfs.Stops[i].Lon >= minLon && gtfs.Stops[i].Lon <= maxLon)
                .Take(600)
                .Select(i => StopDto(gtfs, i));
            return Results.Ok(stops);
        });

        group.MapGet("/stops/{id}", (string id, GtfsStore store) =>
        {
            var gtfs = Require(store);
            if (!gtfs.StopIndex.TryGetValue(id, out var s)) return Results.NotFound();
            return Results.Ok(new
            {
                Stop = StopDto(gtfs, s),
                Routes = gtfs.RoutesByStop[s].Select(r => Summary(gtfs, r)),
            });
        });

        group.MapGet("/stops/search", (string q, GtfsStore store) =>
        {
            var gtfs = Require(store);
            var query = q.Trim();
            if (query.Length < 2) return Results.Ok(Array.Empty<StopSummary>());
            var found = gtfs.Stops
                .Select((s, i) => (s, i))
                .Where(x => gtfs.RoutesByStop[x.i].Length > 0 &&
                            (x.s.Code == query || x.s.Name.Contains(query, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(x => x.s.Code != query)
                .ThenBy(x => x.s.Name)
                .Take(30)
                .Select(x => StopDto(gtfs, x.i));
            return Results.Ok(found);
        });
    }

    public static GtfsData Require(GtfsStore store) => store.Current ?? throw new GtfsNotReadyException();

    public static RouteSummary Summary(GtfsData gtfs, int routeIdx)
    {
        var route = gtfs.Routes[routeIdx];
        var headsigns = MainPatterns(gtfs, routeIdx).Select(p => p.Headsign).Distinct().ToArray();
        return new RouteSummary(route.Id, route.ShortName, LiveBuilder.KindName(route.Kind), headsigns);
    }

    public static StopSummary StopDto(GtfsData gtfs, int stopIdx)
    {
        var s = gtfs.Stops[stopIdx];
        return new StopSummary(s.Id, s.Code, s.Name, s.Lat, s.Lon, gtfs.RoutesByStop[stopIdx].Select(r => gtfs.Routes[r].ShortName).ToArray());
    }

    /// <summary>Per ogni direzione, il percorso con più corse (quello "principale").</summary>
    public static IEnumerable<Pattern> MainPatterns(GtfsData gtfs, int routeIdx) =>
        gtfs.PatternsByRoute[routeIdx]
            .Select(i => gtfs.Patterns[i])
            .GroupBy(p => p.Direction)
            .OrderBy(g => g.Key)
            .Select(g => g.MaxBy(p => p.Trips.Length)!);

    public static RouteDetail Detail(GtfsData gtfs, int routeIdx)
    {
        var route = gtfs.Routes[routeIdx];
        var directions = MainPatterns(gtfs, routeIdx).Select(p => new DirectionDetail(
            p.Direction,
            p.Headsign,
            p.Stops.Select(s => StopDto(gtfs, s)).ToList(),
            SimplifiedShape(gtfs.Shapes[p.ShapeIdx]))).ToList();
        return new RouteDetail(route.Id, route.ShortName, LiveBuilder.KindName(route.Kind), directions);
    }

    /// <summary>Tracciato semplificato (Douglas-Peucker, ~4 m) e arrotondato, per alleggerire la risposta.</summary>
    public static double[][] SimplifiedShape(Shape shape, double toleranceMeters = 4)
    {
        var n = shape.Lat.Length;
        if (n <= 2) return Enumerable.Range(0, n).Select(i => new[] { Math.Round(shape.Lat[i], 5), Math.Round(shape.Lon[i], 5) }).ToArray();
        var keep = new bool[n];
        keep[0] = keep[n - 1] = true;
        var stack = new Stack<(int, int)>();
        stack.Push((0, n - 1));
        while (stack.Count > 0)
        {
            var (a, b) = stack.Pop();
            double maxDist = 0;
            var index = -1;
            for (var i = a + 1; i < b; i++)
            {
                var d = GeoMath.ProjectOnSegment(shape.Lat[i], shape.Lon[i], shape.Lat[a], shape.Lon[a], shape.Lat[b], shape.Lon[b]).Distance;
                if (d > maxDist) { maxDist = d; index = i; }
            }
            if (index < 0 || maxDist <= toleranceMeters) continue;
            keep[index] = true;
            stack.Push((a, index));
            stack.Push((index, b));
        }
        return Enumerable.Range(0, n).Where(i => keep[i])
            .Select(i => new[] { Math.Round(shape.Lat[i], 5), Math.Round(shape.Lon[i], 5) }).ToArray();
    }
}
