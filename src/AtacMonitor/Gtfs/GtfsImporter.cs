// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.IO.Compression;
using System.Text;
using AtacMonitor.Geo;
using AtacMonitor.Time;

namespace AtacMonitor.Gtfs;

/// <summary>
/// Converte lo zip GTFS statico in un <see cref="GtfsData"/> compatto: tiene solo bus e tram
/// e riduce i 5 milioni di orari a "percorsi tipo" con i tempi medi per fascia oraria.
/// </summary>
public sealed class GtfsImporter(ILogger<GtfsImporter> logger)
{
    private sealed record RawTrip(string Id, int RouteIdx, int ServiceIdx, string ShapeId, byte Direction, string Headsign);

    private sealed class PatternBuilder
    {
        public required int RouteIdx;
        public required byte Direction;
        public required string ShapeId;
        public required int[] Stops;
        public required int[] Sequences;
        public required double[] GivenDist; // NaN se mancante
        public readonly Dictionary<string, int> Headsigns = [];
        public readonly Dictionary<int, (double[] Sum, int[] Count)> Segments = [];
        public readonly List<(int RawTrip, int Start)> Trips = [];
    }

    public GtfsData Import(string zipPath, string sourceVersion, CancellationToken ct = default)
    {
        var started = DateTimeOffset.UtcNow;
        using var zip = ZipFile.OpenRead(zipPath);

        CsvReader Open(string name)
        {
            var entry = zip.Entries.FirstOrDefault(e => e.FullName.Equals(name, StringComparison.OrdinalIgnoreCase)
                                                        || e.FullName.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase))
                        ?? throw new InvalidDataException($"Il file GTFS non contiene {name}");
            return new CsvReader(entry.Open());
        }

        bool Has(string name) => zip.Entries.Any(e => e.FullName.EndsWith(name, StringComparison.OrdinalIgnoreCase));

        // --- Linee (solo tram e bus) ---
        var routes = new List<Route>();
        using (var csv = Open("routes.txt"))
        {
            int cId = csv.Column("route_id"), cShort = csv.Column("route_short_name"), cLong = csv.Column("route_long_name"),
                cType = csv.Column("route_type"), cAgency = csv.Column("agency_id");
            while (csv.Read())
            {
                if (!int.TryParse(csv.Get(cType), out var type)) continue;
                RouteKind? kind = type switch
                {
                    0 or (>= 900 and < 1000) => RouteKind.Tram,
                    3 or (>= 700 and < 800) => RouteKind.Bus,
                    _ => null,
                };
                if (kind is null) continue;
                var shortName = csv.Get(cShort);
                routes.Add(new Route(csv.Get(cId), shortName.Length > 0 ? shortName : csv.Get(cId), csv.Get(cLong), kind.Value, csv.Get(cAgency)));
            }
        }
        var routeIndex = routes.Select((r, i) => (r.Id, i)).ToDictionary(x => x.Id, x => x.i);

        // --- Fermate ---
        var stops = new List<Stop>();
        using (var csv = Open("stops.txt"))
        {
            int cId = csv.Column("stop_id"), cCode = csv.Column("stop_code"), cName = csv.Column("stop_name"),
                cLat = csv.Column("stop_lat"), cLon = csv.Column("stop_lon"), cType = csv.Column("location_type");
            while (csv.Read())
            {
                var type = csv.Get(cType);
                if (type.Length > 0 && type != "0") continue; // stazioni, ingressi, ecc.
                if (!TryDouble(csv.Get(cLat), out var lat) || !TryDouble(csv.Get(cLon), out var lon)) continue;
                var code = csv.Get(cCode);
                stops.Add(new Stop(csv.Get(cId), code.Length > 0 ? code : csv.Get(cId), Tidy(csv.Get(cName)), lat, lon));
            }
        }
        var stopIndex = stops.Select((s, i) => (s.Id, i)).ToDictionary(x => x.Id, x => x.i);

        // --- Calendario ---
        var serviceDates = new Dictionary<string, SortedSet<DateOnly>>();
        if (Has("calendar.txt"))
        {
            using var csv = Open("calendar.txt");
            string[] days = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];
            var cDays = days.Select(csv.Column).ToArray();
            int cId = csv.Column("service_id"), cStart = csv.Column("start_date"), cEnd = csv.Column("end_date");
            while (csv.Read())
            {
                if (!TryDate(csv.Get(cStart), out var start) || !TryDate(csv.Get(cEnd), out var end)) continue;
                var set = Dates(serviceDates, csv.Get(cId));
                for (var d = start; d <= end; d = d.AddDays(1))
                {
                    var dow = ((int)d.DayOfWeek + 6) % 7; // lunedì = 0
                    if (csv.Get(cDays[dow]) == "1") set.Add(d);
                }
            }
        }
        if (Has("calendar_dates.txt"))
        {
            using var csv = Open("calendar_dates.txt");
            int cId = csv.Column("service_id"), cDate = csv.Column("date"), cType = csv.Column("exception_type");
            while (csv.Read())
            {
                if (!TryDate(csv.Get(cDate), out var date)) continue;
                var set = Dates(serviceDates, csv.Get(cId));
                if (csv.Get(cType) == "2") set.Remove(date); else set.Add(date);
            }
        }
        var services = serviceDates
            .Select(kv => new Service(kv.Key, kv.Value.ToArray(), DominantDayType(kv.Value)))
            .ToList();
        var serviceIndex = services.Select((s, i) => (s.Id, i)).ToDictionary(x => x.Id, x => x.i);

        // --- Corse ---
        var rawTrips = new List<RawTrip>();
        var rawTripIndex = new Dictionary<string, int>();
        using (var csv = Open("trips.txt"))
        {
            int cId = csv.Column("trip_id"), cRoute = csv.Column("route_id"), cService = csv.Column("service_id"),
                cShape = csv.Column("shape_id"), cDir = csv.Column("direction_id"), cHead = csv.Column("trip_headsign");
            while (csv.Read())
            {
                if (!routeIndex.TryGetValue(csv.Get(cRoute), out var r)) continue;
                if (!serviceIndex.TryGetValue(csv.Get(cService), out var s)) continue;
                var trip = new RawTrip(csv.Get(cId), r, s, csv.Get(cShape), csv.Get(cDir) == "1" ? (byte)1 : (byte)0, Tidy(csv.Get(cHead)));
                rawTripIndex[trip.Id] = rawTrips.Count;
                rawTrips.Add(trip);
            }
        }
        ct.ThrowIfCancellationRequested();

        // --- Orari: raggruppati per corsa, trasformati in percorsi tipo ---
        var patterns = new Dictionary<string, PatternBuilder>();
        var keyBuilder = new StringBuilder();
        var rows = new List<(int Seq, int Stop, int Arr, int Dep, double Dist)>(80);
        string? currentTrip = null;
        long rowCount = 0;

        void Flush()
        {
            if (currentTrip is null || rows.Count < 2 || !rawTripIndex.TryGetValue(currentTrip, out var rt)) return;
            var trip = rawTrips[rt];
            rows.Sort((a, b) => a.Seq.CompareTo(b.Seq));

            keyBuilder.Clear().Append(trip.RouteIdx).Append('|').Append(trip.Direction).Append('|').Append(trip.ShapeId);
            foreach (var row in rows) keyBuilder.Append('|').Append(row.Stop);
            var key = keyBuilder.ToString();

            if (!patterns.TryGetValue(key, out var pb))
            {
                pb = new PatternBuilder
                {
                    RouteIdx = trip.RouteIdx,
                    Direction = trip.Direction,
                    ShapeId = trip.ShapeId,
                    Stops = rows.Select(x => x.Stop).ToArray(),
                    Sequences = rows.Select(x => x.Seq).ToArray(),
                    GivenDist = rows.Select(x => x.Dist).ToArray(),
                };
                patterns[key] = pb;
            }
            else
            {
                // Completa le distanze mancanti con quelle di altre corse dello stesso percorso.
                for (var i = 0; i < rows.Count; i++)
                    if (double.IsNaN(pb.GivenDist[i]) && !double.IsNaN(rows[i].Dist)) pb.GivenDist[i] = rows[i].Dist;
            }

            pb.Headsigns[trip.Headsign] = pb.Headsigns.GetValueOrDefault(trip.Headsign) + 1;
            var start = rows[0].Dep >= 0 ? rows[0].Dep : rows[0].Arr;
            if (start >= 0) pb.Trips.Add((rt, start));

            var dayType = services[trip.ServiceIdx].DayType;
            for (var i = 0; i < rows.Count - 1; i++)
            {
                var from = rows[i].Dep >= 0 ? rows[i].Dep : rows[i].Arr;
                var to = rows[i + 1].Dep >= 0 ? rows[i + 1].Dep : rows[i + 1].Arr;
                if (from < 0 || to < 0) continue;
                var duration = to - from;
                if (duration < 0 || duration > 3600) continue;
                var k = Pattern.ScheduleKey(dayType, from / 3600 % 24);
                if (!pb.Segments.TryGetValue(k, out var acc))
                    pb.Segments[k] = acc = (new double[rows.Count - 1], new int[rows.Count - 1]);
                acc.Sum[i] += duration;
                acc.Count[i]++;
            }
        }

        using (var csv = Open("stop_times.txt"))
        {
            int cTrip = csv.Column("trip_id"), cArr = csv.Column("arrival_time"), cDep = csv.Column("departure_time"),
                cStop = csv.Column("stop_id"), cSeq = csv.Column("stop_sequence"), cDist = csv.Column("shape_dist_traveled");
            var skipTrip = false;
            while (csv.Read())
            {
                rowCount++;
                var tripId = csv.Get(cTrip);
                if (tripId != currentTrip)
                {
                    Flush();
                    rows.Clear();
                    currentTrip = tripId;
                    skipTrip = !rawTripIndex.ContainsKey(tripId);
                    if ((rowCount & 0x7FFFF) == 0) ct.ThrowIfCancellationRequested();
                }
                if (skipTrip) continue;
                if (!stopIndex.TryGetValue(csv.Get(cStop), out var stop)) { skipTrip = true; rows.Clear(); continue; }
                rows.Add((int.Parse(csv.Get(cSeq), CultureInfo.InvariantCulture), stop,
                    ParseTime(csv.Get(cArr)), ParseTime(csv.Get(cDep)),
                    TryDouble(csv.Get(cDist), out var d) ? d : double.NaN));
            }
            Flush();
        }

        // --- Tracciati usati ---
        var neededShapes = patterns.Values.Select(p => p.ShapeId).Where(s => s.Length > 0).ToHashSet();
        var shapePoints = new Dictionary<string, List<(int Seq, double Lat, double Lon, double Dist)>>();
        if (Has("shapes.txt"))
        {
            using var csv = Open("shapes.txt");
            int cId = csv.Column("shape_id"), cLat = csv.Column("shape_pt_lat"), cLon = csv.Column("shape_pt_lon"),
                cSeq = csv.Column("shape_pt_sequence"), cDist = csv.Column("shape_dist_traveled");
            while (csv.Read())
            {
                var id = csv.Get(cId);
                if (!neededShapes.Contains(id)) continue;
                if (!TryDouble(csv.Get(cLat), out var lat) || !TryDouble(csv.Get(cLon), out var lon)) continue;
                (shapePoints.TryGetValue(id, out var list) ? list : shapePoints[id] = []).Add(
                    (int.Parse(csv.Get(cSeq), CultureInfo.InvariantCulture), lat, lon, TryDouble(csv.Get(cDist), out var d) ? d : double.NaN));
            }
        }

        var shapes = new List<Shape>();
        var shapeIndex = new Dictionary<string, int>();
        var shapeGivenLength = new List<double>();
        foreach (var (id, pts) in shapePoints)
        {
            pts.Sort((a, b) => a.Seq.CompareTo(b.Seq));
            shapeIndex[id] = shapes.Count;
            shapes.Add(BuildShape(id, pts.Select(p => (p.Lat, p.Lon)).ToList()));
            shapeGivenLength.Add(pts.Count > 0 ? pts[^1].Dist : double.NaN);
        }

        // --- Percorsi tipo definitivi ---
        var finalPatterns = new List<Pattern>();
        var finalTrips = new List<Trip>();
        foreach (var pb in patterns.Values.OrderBy(p => routes[p.RouteIdx].ShortName, NaturalComparer.Instance).ThenBy(p => p.Direction))
        {
            if (!shapeIndex.TryGetValue(pb.ShapeId, out var shapeIdx))
            {
                // Nessun tracciato: si usa la spezzata che unisce le fermate.
                shapeIdx = shapes.Count;
                var id = $"stops:{finalPatterns.Count}";
                shapeIndex[id] = shapeIdx;
                shapes.Add(BuildShape(id, pb.Stops.Select(s => (stops[s].Lat, stops[s].Lon)).ToList()));
                shapeGivenLength.Add(double.NaN);
            }
            var shape = shapes[shapeIdx];
            var given = shapeGivenLength[shapeIdx];
            var scale = given > 0 && !double.IsNaN(given) ? shape.Length / given : double.NaN;
            var stopDist = ComputeStopDistances(shape, pb.Stops.Select(s => stops[s]).ToArray(), pb.GivenDist, scale);

            var scheduled = new Dictionary<int, float[]>();
            foreach (var (k, acc) in pb.Segments)
                scheduled[k] = acc.Sum.Select((sum, i) => acc.Count[i] > 0 ? (float)(sum / acc.Count[i]) : float.NaN).ToArray();

            var patternIdx = finalPatterns.Count;
            var tripIdx = new List<int>();
            foreach (var (raw, start) in pb.Trips.OrderBy(t => t.Start))
            {
                var t = rawTrips[raw];
                tripIdx.Add(finalTrips.Count);
                finalTrips.Add(new Trip(t.Id, patternIdx, t.ServiceIdx, start, t.Headsign));
            }

            finalPatterns.Add(new Pattern
            {
                Index = patternIdx,
                RouteIdx = pb.RouteIdx,
                Direction = pb.Direction,
                ShapeIdx = shapeIdx,
                Headsign = pb.Headsigns.MaxBy(kv => kv.Value).Key,
                Stops = pb.Stops,
                StopSequences = pb.Sequences,
                StopDist = stopDist,
                ScheduledSegments = scheduled,
                Trips = tripIdx.ToArray(),
            });
        }

        // Tiene solo le linee che hanno almeno un percorso.
        var usedRoutes = finalPatterns.Select(p => p.RouteIdx).ToHashSet();
        var routeRemap = new Dictionary<int, int>();
        var keptRoutes = new List<Route>();
        for (var i = 0; i < routes.Count; i++)
        {
            if (!usedRoutes.Contains(i)) continue;
            routeRemap[i] = keptRoutes.Count;
            keptRoutes.Add(routes[i]);
        }
        var remappedPatterns = finalPatterns.Select(p => new Pattern
        {
            Index = p.Index,
            RouteIdx = routeRemap[p.RouteIdx],
            Direction = p.Direction,
            ShapeIdx = p.ShapeIdx,
            Headsign = p.Headsign,
            Stops = p.Stops,
            StopSequences = p.StopSequences,
            StopDist = p.StopDist,
            ScheduledSegments = p.ScheduledSegments,
            Trips = p.Trips,
        }).ToArray();

        var data = new GtfsData
        {
            ImportedAt = DateTimeOffset.UtcNow,
            SourceVersion = sourceVersion,
            Routes = keptRoutes.ToArray(),
            Stops = stops.ToArray(),
            Services = services.ToArray(),
            Shapes = shapes.ToArray(),
            Patterns = remappedPatterns,
            Trips = finalTrips.ToArray(),
        }.BuildIndexes();

        logger.LogInformation(
            "GTFS importato in {Seconds:F1}s: {Routes} linee, {Patterns} percorsi, {Trips} corse, {Stops} fermate, {Rows} orari letti",
            (DateTimeOffset.UtcNow - started).TotalSeconds, data.Routes.Length, data.Patterns.Length, data.Trips.Length, data.Stops.Length, rowCount);
        return data;
    }

    private static Shape BuildShape(string id, List<(double Lat, double Lon)> pts)
    {
        // Rimuove i punti duplicati consecutivi e ricalcola le distanze dalla geometria.
        var lat = new List<double>(pts.Count);
        var lon = new List<double>(pts.Count);
        var dist = new List<double>(pts.Count);
        foreach (var (la, lo) in pts)
        {
            if (lat.Count > 0 && Math.Abs(lat[^1] - la) < 1e-7 && Math.Abs(lon[^1] - lo) < 1e-7) continue;
            dist.Add(lat.Count == 0 ? 0 : dist[^1] + GeoMath.Haversine(lat[^1], lon[^1], la, lo));
            lat.Add(la);
            lon.Add(lo);
        }
        return new Shape { Id = id, Lat = lat.ToArray(), Lon = lon.ToArray(), Dist = dist.ToArray() };
    }

    /// <summary>
    /// Distanza di ogni fermata lungo il tracciato. Usa la distanza dichiarata nel GTFS come suggerimento
    /// e la proiezione geometrica per correggerla o per sostituirla quando manca.
    /// </summary>
    internal static double[] ComputeStopDistances(Shape shape, Stop[] stops, double[] given, double scale)
    {
        var result = new double[stops.Length];
        var prev = 0d;
        for (var i = 0; i < stops.Length; i++)
        {
            var s = stops[i];
            double along;
            if (!double.IsNaN(scale) && !double.IsNaN(given[i]))
            {
                var hint = given[i] * scale;
                along = shape.Project(s.Lat, s.Lon, Math.Max(prev, hint - 400), hint + 400).Along;
            }
            else
            {
                along = shape.ProjectFirstPass(s.Lat, s.Lon, prev, double.MaxValue).Along;
            }
            if (i == 0) along = Math.Min(along, 50); // il capolinea è all'inizio del tracciato
            prev = Math.Max(prev, along);
            result[i] = prev;
        }
        return result;
    }

    private static SortedSet<DateOnly> Dates(Dictionary<string, SortedSet<DateOnly>> map, string id) =>
        map.TryGetValue(id, out var set) ? set : map[id] = [];

    private static DayType DominantDayType(IEnumerable<DateOnly> dates)
    {
        var counts = new int[3];
        foreach (var d in dates) counts[(int)RomeClock.GetDayType(d)]++;
        return (DayType)Array.IndexOf(counts, counts.Max());
    }

    internal static int ParseTime(string s)
    {
        // H:MM:SS o HH:MM:SS, anche oltre le 24
        if (s.Length < 7) return -1;
        var span = s.AsSpan().Trim();
        var c1 = span.IndexOf(':');
        if (c1 < 0 || span.Length < c1 + 6) return -1;
        if (!int.TryParse(span[..c1], NumberStyles.None, CultureInfo.InvariantCulture, out var h)) return -1;
        if (!int.TryParse(span.Slice(c1 + 1, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var m)) return -1;
        if (!int.TryParse(span.Slice(c1 + 4, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var sec)) return -1;
        return h * 3600 + m * 60 + sec;
    }

    private static bool TryDouble(string s, out double value) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    private static bool TryDate(string s, out DateOnly date) =>
        DateOnly.TryParseExact(s.Trim(), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    /// <summary>"TERMINI (MA-MB-FS)" → "Termini (MA-MB-FS)"; lascia le sigle brevi in maiuscolo.</summary>
    internal static string Tidy(string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name.Any(char.IsLower)) return name;
        var sb = new StringBuilder(name.Length);
        var words = name.Split(' ');
        for (var w = 0; w < words.Length; w++)
        {
            if (w > 0) sb.Append(' ');
            var word = words[w];
            var keepUpper = word.StartsWith('(') || IsRoman(word);
            if (keepUpper) { sb.Append(word); continue; }
            if (w > 0 && SmallWords.Contains(word)) { sb.Append(word.ToLowerInvariant()); continue; }
            var lower = word.ToLowerInvariant().ToCharArray();
            var capitalize = true;
            for (var i = 0; i < lower.Length; i++)
            {
                if (char.IsLetter(lower[i]))
                {
                    if (capitalize) lower[i] = char.ToUpperInvariant(lower[i]);
                    capitalize = false;
                }
                else capitalize = lower[i] is '/' or '-' or '\'';
            }
            sb.Append(lower);
        }
        return sb.ToString();
    }

    private static readonly HashSet<string> SmallWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "di", "del", "della", "dello", "dei", "degli", "delle", "da", "dal", "dalla", "e", "a", "al", "alla", "in", "per",
    };

    private static bool IsRoman(string word) =>
        word.Length is > 1 and <= 5 && word.All(c => c is 'I' or 'V' or 'X');
}
