// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using AtacMonitor.Geo;
using AtacMonitor.Time;

namespace AtacMonitor.Gtfs;

public enum RouteKind : byte
{
    Tram = 0,
    Bus = 3,
}

public sealed record Route(string Id, string ShortName, string LongName, RouteKind Kind, string Agency);

public sealed record Stop(string Id, string Code, string Name, double Lat, double Lon);

public sealed record Service(string Id, DateOnly[] Dates, DayType DayType);

public sealed record Trip(string Id, int PatternIdx, int ServiceIdx, int StartSec, string Headsign);

/// <summary>Tracciato di una linea, con la distanza progressiva (in metri) di ogni punto.</summary>
public sealed class Shape
{
    public required string Id { get; init; }
    public required double[] Lat { get; init; }
    public required double[] Lon { get; init; }
    public required double[] Dist { get; init; }

    public double Length => Dist.Length == 0 ? 0 : Dist[^1];

    /// <summary>Indice del primo segmento (i, i+1) che termina dopo la distanza indicata.</summary>
    private int SegmentAt(double dist)
    {
        var idx = Array.BinarySearch(Dist, dist);
        if (idx < 0) idx = ~idx - 1;
        return Math.Clamp(idx, 0, Math.Max(0, Dist.Length - 2));
    }

    /// <summary>
    /// Proietta un punto sul tracciato, cercando solo nella finestra di distanze [from, to].
    /// Restituisce la distanza lungo il tracciato e quanto il punto dista dalla linea (metri).
    /// </summary>
    public (double Along, double Offset) Project(double lat, double lon, double from = 0, double to = double.MaxValue)
    {
        if (Dist.Length < 2) return (0, Dist.Length == 1 ? GeoMath.Haversine(lat, lon, Lat[0], Lon[0]) : double.MaxValue);
        var best = (Along: 0d, Offset: double.MaxValue);
        for (var i = SegmentAt(Math.Max(0, from)); i < Dist.Length - 1 && Dist[i] <= to; i++)
        {
            var (t, off) = GeoMath.ProjectOnSegment(lat, lon, Lat[i], Lon[i], Lat[i + 1], Lon[i + 1]);
            if (off < best.Offset)
                best = (Dist[i] + t * (Dist[i + 1] - Dist[i]), off);
        }
        best.Along = Math.Clamp(best.Along, Math.Max(0, from), Math.Min(Length, to));
        return best;
    }

    /// <summary>
    /// Come <see cref="Project"/>, ma si ferma al primo passaggio vicino al punto (utile per i percorsi ad anello).
    /// </summary>
    public (double Along, double Offset) ProjectFirstPass(double lat, double lon, double from, double to, double nearThreshold = 60)
    {
        if (Dist.Length < 2) return Project(lat, lon, from, to);
        var best = (Along: from, Offset: double.MaxValue);
        for (var i = SegmentAt(Math.Max(0, from)); i < Dist.Length - 1 && Dist[i] <= to; i++)
        {
            var (t, off) = GeoMath.ProjectOnSegment(lat, lon, Lat[i], Lon[i], Lat[i + 1], Lon[i + 1]);
            if (off < best.Offset)
                best = (Dist[i] + t * (Dist[i + 1] - Dist[i]), off);
            else if (best.Offset <= nearThreshold && off > best.Offset + 80)
                break; // il primo passaggio vicino alla fermata è stato superato
        }
        best.Along = Math.Clamp(best.Along, Math.Max(0, from), Math.Min(Length, to));
        return best;
    }

    public (double Lat, double Lon) PointAt(double dist)
    {
        if (Dist.Length == 0) return (0, 0);
        if (Dist.Length == 1) return (Lat[0], Lon[0]);
        var i = SegmentAt(dist);
        var len = Dist[i + 1] - Dist[i];
        var t = len <= 0 ? 0 : Math.Clamp((dist - Dist[i]) / len, 0, 1);
        return (Lat[i] + t * (Lat[i + 1] - Lat[i]), Lon[i] + t * (Lon[i + 1] - Lon[i]));
    }

    public double BearingAt(double dist)
    {
        if (Dist.Length < 2) return 0;
        var i = SegmentAt(dist);
        // Salta i segmenti di lunghezza nulla per avere una direzione sensata.
        var j = i + 1;
        while (j < Dist.Length - 1 && Dist[j] - Dist[i] < 1) j++;
        return GeoMath.Bearing(Lat[i], Lon[i], Lat[j], Lon[j]);
    }
}

/// <summary>
/// Percorso tipo: tutte le corse di una linea, in una direzione, con la stessa sequenza di fermate e lo stesso tracciato.
/// </summary>
public sealed class Pattern
{
    public required int Index { get; init; }
    public required int RouteIdx { get; init; }
    public required byte Direction { get; init; }
    public required int ShapeIdx { get; init; }
    public required string Headsign { get; init; }
    public required int[] Stops { get; init; }
    public required int[] StopSequences { get; init; }
    /// <summary>Distanza di ogni fermata lungo il tracciato (metri), non decrescente.</summary>
    public required double[] StopDist { get; init; }
    /// <summary>
    /// Tempo da orario (secondi) tra la partenza dalla fermata i e quella dalla fermata i+1,
    /// indicizzato per <c>(int)dayType * 24 + ora</c>. NaN dove non ci sono corse.
    /// </summary>
    public required Dictionary<int, float[]> ScheduledSegments { get; init; }
    /// <summary>Indici delle corse ordinati per orario di partenza.</summary>
    public required int[] Trips { get; init; }

    public static int ScheduleKey(DayType dayType, int hour) => (int)dayType * 24 + hour;

    /// <summary>Indice della fermata nel percorso, a partire da <paramref name="fromIndex"/> (gestisce le fermate ripetute).</summary>
    public int IndexOfStop(int stopIdx, int fromIndex = 0)
    {
        for (var i = Math.Max(0, fromIndex); i < Stops.Length; i++)
            if (Stops[i] == stopIdx) return i;
        return -1;
    }

    public int IndexOfSequence(int sequence)
    {
        var i = Array.BinarySearch(StopSequences, sequence);
        return i >= 0 ? i : -1;
    }
}

public sealed class GtfsData
{
    public required DateTimeOffset ImportedAt { get; init; }
    public required string SourceVersion { get; init; }
    public required Route[] Routes { get; init; }
    public required Stop[] Stops { get; init; }
    public required Service[] Services { get; init; }
    public required Shape[] Shapes { get; init; }
    public required Pattern[] Patterns { get; init; }
    public required Trip[] Trips { get; init; }

    public Dictionary<string, int> RouteIndex { get; private set; } = [];
    public Dictionary<string, int> StopIndex { get; private set; } = [];
    public Dictionary<string, int> TripIndex { get; private set; } = [];
    public int[][] PatternsByRoute { get; private set; } = [];
    /// <summary>Per ogni fermata, le linee (indici di <see cref="Routes"/>) che vi passano.</summary>
    public int[][] RoutesByStop { get; private set; } = [];
    private Dictionary<DateOnly, HashSet<int>> _servicesByDate = [];
    private StopGrid _grid = null!;

    public GtfsData BuildIndexes()
    {
        RouteIndex = Routes.Select((r, i) => (r.Id, i)).ToDictionary(x => x.Id, x => x.i);
        StopIndex = Stops.Select((s, i) => (s.Id, i)).ToDictionary(x => x.Id, x => x.i);
        TripIndex = new Dictionary<string, int>(Trips.Length);
        for (var i = 0; i < Trips.Length; i++) TripIndex[Trips[i].Id] = i;

        PatternsByRoute = Routes.Select((_, r) => Patterns.Where(p => p.RouteIdx == r).Select(p => p.Index).ToArray()).ToArray();

        var byStop = new HashSet<int>[Stops.Length];
        foreach (var p in Patterns)
            foreach (var s in p.Stops)
                (byStop[s] ??= []).Add(p.RouteIdx);
        RoutesByStop = byStop.Select(set => set?.OrderBy(r => Routes[r].ShortName, NaturalComparer.Instance).ToArray() ?? []).ToArray();

        _servicesByDate = [];
        for (var i = 0; i < Services.Length; i++)
            foreach (var d in Services[i].Dates)
                (_servicesByDate.TryGetValue(d, out var set) ? set : _servicesByDate[d] = []).Add(i);

        _grid = new StopGrid(Stops, RoutesByStop);
        return this;
    }

    public bool IsServiceActive(int serviceIdx, DateOnly date) =>
        _servicesByDate.TryGetValue(date, out var set) && set.Contains(serviceIdx);

    public IEnumerable<int> StopsInBox(double minLat, double minLon, double maxLat, double maxLon) =>
        _grid.Query(minLat, minLon, maxLat, maxLon);

    public Pattern? PatternOfTrip(string tripId) =>
        TripIndex.TryGetValue(tripId, out var t) ? Patterns[Trips[t].PatternIdx] : null;
}

/// <summary>Griglia spaziale semplice per trovare le fermate in un rettangolo.</summary>
internal sealed class StopGrid
{
    private const double Cell = 0.01; // ~1 km
    private readonly Dictionary<(int, int), List<int>> _cells = [];

    public StopGrid(Stop[] stops, int[][] routesByStop)
    {
        for (var i = 0; i < stops.Length; i++)
        {
            if (routesByStop[i].Length == 0) continue; // fermate non servite da bus o tram
            var key = ((int)Math.Floor(stops[i].Lat / Cell), (int)Math.Floor(stops[i].Lon / Cell));
            (_cells.TryGetValue(key, out var list) ? list : _cells[key] = []).Add(i);
        }
    }

    public IEnumerable<int> Query(double minLat, double minLon, double maxLat, double maxLon)
    {
        for (var y = (int)Math.Floor(minLat / Cell); y <= (int)Math.Floor(maxLat / Cell); y++)
            for (var x = (int)Math.Floor(minLon / Cell); x <= (int)Math.Floor(maxLon / Cell); x++)
                if (_cells.TryGetValue((y, x), out var list))
                    foreach (var i in list)
                        yield return i;
    }
}

/// <summary>Ordina "8" prima di "19" e "19" prima di "C2".</summary>
public sealed class NaturalComparer : IComparer<string>
{
    public static readonly NaturalComparer Instance = new();

    public int Compare(string? a, string? b)
    {
        if (a is null || b is null) return string.CompareOrdinal(a, b);
        var na = int.TryParse(a, out var ia);
        var nb = int.TryParse(b, out var ib);
        if (na && nb) return ia.CompareTo(ib);
        if (na != nb) return na ? -1 : 1;
        return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
