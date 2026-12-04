// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO.Compression;
using AtacMonitor.Time;

namespace AtacMonitor.Gtfs;

/// <summary>Salva e carica il modello GTFS in formato binario compresso, così l'avvio non richiede un nuovo import.</summary>
public static class GtfsSerializer
{
    private const int Magic = 0x41544143; // "ATAC"
    private const int FormatVersion = 1;

    public static void Save(GtfsData data, string path)
    {
        var tmp = path + ".tmp";
        using (var file = File.Create(tmp))
        using (var gz = new GZipStream(file, CompressionLevel.Fastest))
        using (var w = new BinaryWriter(gz))
        {
            w.Write(Magic);
            w.Write(FormatVersion);
            w.Write(data.ImportedAt.ToUnixTimeMilliseconds());
            w.Write(data.SourceVersion);

            w.Write(data.Routes.Length);
            foreach (var r in data.Routes)
            {
                w.Write(r.Id); w.Write(r.ShortName); w.Write(r.LongName); w.Write((byte)r.Kind); w.Write(r.Agency);
            }

            w.Write(data.Stops.Length);
            foreach (var s in data.Stops)
            {
                w.Write(s.Id); w.Write(s.Code); w.Write(s.Name); w.Write(s.Lat); w.Write(s.Lon);
            }

            w.Write(data.Services.Length);
            foreach (var s in data.Services)
            {
                w.Write(s.Id); w.Write((byte)s.DayType); w.Write(s.Dates.Length);
                foreach (var d in s.Dates) w.Write(d.DayNumber);
            }

            w.Write(data.Shapes.Length);
            foreach (var s in data.Shapes)
            {
                w.Write(s.Id); w.Write(s.Lat.Length);
                for (var i = 0; i < s.Lat.Length; i++) { w.Write(s.Lat[i]); w.Write(s.Lon[i]); w.Write(s.Dist[i]); }
            }

            w.Write(data.Patterns.Length);
            foreach (var p in data.Patterns)
            {
                w.Write(p.RouteIdx); w.Write(p.Direction); w.Write(p.ShapeIdx); w.Write(p.Headsign);
                w.Write(p.Stops.Length);
                for (var i = 0; i < p.Stops.Length; i++) { w.Write(p.Stops[i]); w.Write(p.StopSequences[i]); w.Write(p.StopDist[i]); }
                w.Write(p.ScheduledSegments.Count);
                foreach (var (key, secs) in p.ScheduledSegments)
                {
                    w.Write(key);
                    foreach (var v in secs) w.Write(v);
                }
                w.Write(p.Trips.Length);
                foreach (var t in p.Trips) w.Write(t);
            }

            w.Write(data.Trips.Length);
            foreach (var t in data.Trips)
            {
                w.Write(t.Id); w.Write(t.PatternIdx); w.Write(t.ServiceIdx); w.Write(t.StartSec); w.Write(t.Headsign);
            }
        }
        File.Move(tmp, path, overwrite: true);
    }

    public static GtfsData Load(string path)
    {
        using var file = File.OpenRead(path);
        using var gz = new GZipStream(file, CompressionMode.Decompress);
        using var r = new BinaryReader(new BufferedStream(gz, 1 << 16));

        if (r.ReadInt32() != Magic || r.ReadInt32() != FormatVersion)
            throw new InvalidDataException("Formato del modello GTFS non riconosciuto");
        var importedAt = DateTimeOffset.FromUnixTimeMilliseconds(r.ReadInt64());
        var version = r.ReadString();

        var routes = new Route[r.ReadInt32()];
        for (var i = 0; i < routes.Length; i++)
            routes[i] = new Route(r.ReadString(), r.ReadString(), r.ReadString(), (RouteKind)r.ReadByte(), r.ReadString());

        var stops = new Stop[r.ReadInt32()];
        for (var i = 0; i < stops.Length; i++)
            stops[i] = new Stop(r.ReadString(), r.ReadString(), r.ReadString(), r.ReadDouble(), r.ReadDouble());

        var services = new Service[r.ReadInt32()];
        for (var i = 0; i < services.Length; i++)
        {
            var id = r.ReadString();
            var dayType = (DayType)r.ReadByte();
            var dates = new DateOnly[r.ReadInt32()];
            for (var d = 0; d < dates.Length; d++) dates[d] = DateOnly.FromDayNumber(r.ReadInt32());
            services[i] = new Service(id, dates, dayType);
        }

        var shapes = new Shape[r.ReadInt32()];
        for (var i = 0; i < shapes.Length; i++)
        {
            var id = r.ReadString();
            var n = r.ReadInt32();
            double[] lat = new double[n], lon = new double[n], dist = new double[n];
            for (var k = 0; k < n; k++) { lat[k] = r.ReadDouble(); lon[k] = r.ReadDouble(); dist[k] = r.ReadDouble(); }
            shapes[i] = new Shape { Id = id, Lat = lat, Lon = lon, Dist = dist };
        }

        var patterns = new Pattern[r.ReadInt32()];
        for (var i = 0; i < patterns.Length; i++)
        {
            var routeIdx = r.ReadInt32();
            var direction = r.ReadByte();
            var shapeIdx = r.ReadInt32();
            var headsign = r.ReadString();
            var n = r.ReadInt32();
            var stopIdx = new int[n];
            var seqs = new int[n];
            var dist = new double[n];
            for (var k = 0; k < n; k++) { stopIdx[k] = r.ReadInt32(); seqs[k] = r.ReadInt32(); dist[k] = r.ReadDouble(); }
            var segCount = r.ReadInt32();
            var scheduled = new Dictionary<int, float[]>(segCount);
            for (var k = 0; k < segCount; k++)
            {
                var key = r.ReadInt32();
                var secs = new float[Math.Max(0, n - 1)];
                for (var j = 0; j < secs.Length; j++) secs[j] = r.ReadSingle();
                scheduled[key] = secs;
            }
            var trips = new int[r.ReadInt32()];
            for (var k = 0; k < trips.Length; k++) trips[k] = r.ReadInt32();
            patterns[i] = new Pattern
            {
                Index = i,
                RouteIdx = routeIdx,
                Direction = direction,
                ShapeIdx = shapeIdx,
                Headsign = headsign,
                Stops = stopIdx,
                StopSequences = seqs,
                StopDist = dist,
                ScheduledSegments = scheduled,
                Trips = trips,
            };
        }

        var tripArr = new Trip[r.ReadInt32()];
        for (var i = 0; i < tripArr.Length; i++)
            tripArr[i] = new Trip(r.ReadString(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadString());

        return new GtfsData
        {
            ImportedAt = importedAt,
            SourceVersion = version,
            Routes = routes,
            Stops = stops,
            Services = services,
            Shapes = shapes,
            Patterns = patterns,
            Trips = tripArr,
        }.BuildIndexes();
    }
}
