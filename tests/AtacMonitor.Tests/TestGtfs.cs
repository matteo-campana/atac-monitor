// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO.Compression;
using System.Text;
using AtacMonitor.Gtfs;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtacMonitor.Tests;

/// <summary>
/// GTFS sintetico: la linea "10" va verso nord in linea retta (4 fermate a ~333 m l'una dall'altra);
/// la linea "C1" è un anello che parte e torna alla stessa fermata.
/// </summary>
public static class TestGtfs
{
    public const double BaseLat = 41.90;
    public const double BaseLon = 12.50;
    /// <summary>Gradi di latitudine per metro (circa).</summary>
    public const double DegPerMeter = 1 / 111_195d;

    public static double LatAt(double meters) => BaseLat + meters * DegPerMeter;

    private static readonly Lazy<GtfsData> Cached = new(() => Import(Build()));

    public static GtfsData Data => Cached.Value;

    public static GtfsData Import(string zipPath) =>
        new GtfsImporter(NullLogger<GtfsImporter>.Instance).Import(zipPath, "test");

    public static string Build(bool withShapeDist = true)
    {
        var files = new Dictionary<string, string>
        {
            ["agency.txt"] = "agency_id,agency_name,agency_url,agency_timezone\nOP1,Atac,http://x,Europe/Rome\n",
            ["routes.txt"] =
                "route_id,agency_id,route_short_name,route_long_name,route_type\n" +
                "10,OP1,10,,3\n" +
                "C1,OP1,C1,,3\n" +
                "MA,OP1,MA,,1\n", // metro: deve essere esclusa
            ["stops.txt"] =
                "stop_id,stop_code,stop_name,stop_lat,stop_lon\n" +
                $"S0,100,\"TERMINI (MA-MB-FS)\",{F(LatAt(0))},{F(BaseLon)}\n" +
                $"S1,101,\"P.ZA DI PORTA MAGGIORE\",{F(LatAt(333))},{F(BaseLon + 0.00005)}\n" +
                $"S2,102,\"VIA NAZIONALE, 10\",{F(LatAt(666))},{F(BaseLon - 0.00005)}\n" +
                $"S3,103,CAPOLINEA NORD,{F(LatAt(1000))},{F(BaseLon)}\n" +
                // anello: va a est e torna
                $"L1,201,ANELLO EST,{F(BaseLat)},{F(BaseLon + 0.004)}\n",
            ["calendar_dates.txt"] =
                "service_id,date,exception_type\n" +
                "FER,20261207,1\nFER,20261209,1\nFER,20261210,1\n" + // lun 7, mer 9, gio 10 (l'8 è festa)
                "FES,20261208,1\nFES,20261213,1\n",
            ["trips.txt"] =
                "route_id,service_id,trip_id,trip_headsign,direction_id,shape_id\n" +
                "10,FER,T1,CAPOLINEA NORD,0,SH10\n" +
                "10,FER,T2,CAPOLINEA NORD,0,SH10\n" +
                "10,FES,T3,CAPOLINEA NORD,0,SH10\n" +
                "C1,FER,R1,ANELLO,0,SHC1\n" +
                "MA,FER,M1,METRO,0,SH10\n",
            ["stop_times.txt"] = StopTimes(withShapeDist),
            ["shapes.txt"] = Shapes(withShapeDist),
        };

        var path = Path.Combine(Path.GetTempPath(), $"atac-test-{Guid.NewGuid():N}.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, content) in files)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(true));
            writer.Write(content);
        }
        return path;
    }

    private static string StopTimes(bool withDist)
    {
        string D(double m) => withDist ? F(m) : "";
        var sb = new StringBuilder("trip_id,arrival_time,departure_time,stop_id,stop_sequence,shape_dist_traveled\n");
        // T1 alle 8:00, tratti da 60/90/120 s
        sb.Append($"T1,08:00:00,08:00:00,S0,1,{D(0)}\nT1,08:01:00,08:01:00,S1,2,{D(333)}\nT1,08:02:30,08:02:30,S2,3,{D(666)}\nT1,08:04:30,08:04:30,S3,4,{D(1000)}\n");
        // T2 alle 8:20, tratti da 80/100/140 s
        sb.Append($"T2,08:20:00,08:20:00,S0,1,{D(0)}\nT2,08:21:20,08:21:20,S1,2,{D(333)}\nT2,08:23:00,08:23:00,S2,3,{D(666)}\nT2,08:25:20,08:25:20,S3,4,{D(1000)}\n");
        // T3 festiva, oltre la mezzanotte (25:10)
        sb.Append($"T3,25:10:00,25:10:00,S0,1,{D(0)}\nT3,25:11:00,25:11:00,S1,2,{D(333)}\nT3,25:12:00,25:12:00,S2,3,{D(666)}\nT3,25:13:00,25:13:00,S3,4,{D(1000)}\n");
        // anello: S0 → L1 → S0 (la stessa fermata due volte)
        sb.Append("R1,09:00:00,09:00:00,S0,1,\nR1,09:03:00,09:03:00,L1,2,\nR1,09:06:00,09:06:00,S0,3,\n");
        sb.Append("M1,08:00:00,08:00:00,S0,1,\nM1,08:02:00,08:02:00,S3,2,\n");
        return sb.ToString();
    }

    private static string Shapes(bool withDist)
    {
        var sb = new StringBuilder("shape_id,shape_pt_lat,shape_pt_lon,shape_pt_sequence,shape_dist_traveled\n");
        for (var i = 0; i <= 10; i++)
            sb.Append($"SH10,{F(LatAt(i * 100))},{F(BaseLon)},{i + 1},{(withDist ? F(i * 100) : "")}\n");
        // anello: est e ritorno, su due binari vicini (come le corsie opposte di una strada)
        double[][] loop = [[BaseLat, BaseLon], [BaseLat, BaseLon + 0.004], [BaseLat + 0.0002, BaseLon + 0.004], [BaseLat + 0.0002, BaseLon]];
        for (var i = 0; i < loop.Length; i++)
            sb.Append($"SHC1,{F(loop[i][0])},{F(loop[i][1])},{i + 1},\n");
        return sb.ToString();
    }

    private static string F(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
}
