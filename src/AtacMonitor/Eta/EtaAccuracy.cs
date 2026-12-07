// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using AtacMonitor.Data;
using AtacMonitor.Gtfs;
using AtacMonitor.Realtime;
using AtacMonitor.Time;

namespace AtacMonitor.Eta;

/// <summary>Stima d'arrivo mostrata a qualcuno: tempi in secondi a partire da <see cref="At"/>.</summary>
public sealed record EtaPrediction(
    string TripId, int StopIdx, string RouteId, DateTimeOffset At, double EtaSec, double LowSec, double HighSec, bool Live);

/// <summary>
/// Misura quanto sono precise le stime: tiene da parte quelle mostrate nell'app e, quando il bus passa
/// davvero dalla fermata, calcola di quanto si sono sbagliate.
/// </summary>
public sealed class EtaAccuracyTracker
{
    /// <summary>
    /// Fasce di orizzonte (secondi): per ogni corsa e fermata si tiene solo la prima stima di ogni fascia,
    /// così chi tiene l'app aperta per dieci minuti non registra centinaia di stime quasi uguali.
    /// </summary>
    public static readonly int[] HorizonEdges = [120, 300, 600, 900, 1200, 1800];

    /// <summary>Le stime si leggono arrotondate al minuto: un piccolo margine per l'intervallo mostrato.</summary>
    public const double IntervalTolerance = 30;

    /// <summary>Oltre questo ritardo rispetto alla stima si rinuncia ad aspettare il passaggio.</summary>
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromMinutes(45);
    private const int MaxPending = 5000;

    private readonly Dictionary<(string Trip, int Stop), Pending> _pending = [];
    private readonly Lock _lock = new();

    /// <summary>Stime scartate perché il passaggio non è mai stato rilevato (corsa saltata, bus fuori percorso…).</summary>
    public long Expired { get; private set; }
    /// <summary>Stime scartate perché il passaggio è stato rilevato con un istante poco preciso.</summary>
    public long Unreliable { get; private set; }
    public int PendingCount { get { lock (_lock) return _pending.Count; } }

    public static int Bucket(double etaSec)
    {
        for (var i = 0; i < HorizonEdges.Length; i++)
            if (etaSec < HorizonEdges[i]) return i;
        return HorizonEdges.Length;
    }

    public void Record(IEnumerable<EtaPrediction> predictions)
    {
        lock (_lock)
        {
            foreach (var p in predictions)
            {
                var key = (p.TripId, p.StopIdx);
                if (!_pending.TryGetValue(key, out var pending))
                {
                    if (_pending.Count >= MaxPending) continue;
                    _pending[key] = pending = new Pending();
                }
                var bit = 1 << Bucket(p.EtaSec);
                if ((pending.Buckets & bit) != 0) continue;
                pending.Buckets |= bit;
                pending.Items.Add(p);
                var deadline = p.At + TimeSpan.FromSeconds(p.HighSec) + GiveUpAfter;
                if (deadline > pending.Deadline) pending.Deadline = deadline;
            }
        }
    }

    /// <summary>Abbina i passaggi appena rilevati alle stime in attesa e restituisce le valutazioni.</summary>
    public List<EtaEvaluation> Resolve(GtfsData gtfs, IEnumerable<StopPassage> passages, DateTimeOffset now)
    {
        var result = new List<EtaEvaluation>();
        lock (_lock)
        {
            foreach (var passage in passages)
            {
                if (!_pending.Remove((passage.TripId, passage.StopIdx), out var pending)) continue;
                if (!passage.Reliable)
                {
                    Unreliable += pending.Items.Count;
                    continue;
                }
                var pattern = gtfs.Patterns[passage.PatternIdx];
                // Il passaggio è la partenza dalla fermata; al capolinea finale è l'arrivo.
                var isLast = pattern.Stops[^1] == passage.StopIdx;
                var arrival = passage.Time - TimeSpan.FromSeconds(isLast ? 0 : EtaCalculator.DwellSeconds);
                foreach (var p in pending.Items)
                    result.Add(Evaluate(gtfs, p, arrival));
            }

            foreach (var (key, pending) in _pending.Where(kv => kv.Value.Deadline < now).ToList())
            {
                Expired += pending.Items.Count;
                _pending.Remove(key);
            }
        }
        return result;
    }

    public static EtaEvaluation Evaluate(GtfsData gtfs, EtaPrediction p, DateTimeOffset actualArrival)
    {
        var actual = (actualArrival - p.At).TotalSeconds;
        var local = RomeClock.ToLocal(p.At);
        return new EtaEvaluation
        {
            RouteId = p.RouteId,
            StopId = gtfs.Stops[p.StopIdx].Id,
            PredictedAt = p.At.ToUnixTimeSeconds(),
            HorizonSec = (int)Math.Round(p.EtaSec),
            ErrorSec = (float)(actual - p.EtaSec),
            InInterval = actual >= p.LowSec - IntervalTolerance && actual <= p.HighSec + IntervalTolerance,
            Live = p.Live,
            DayType = (byte)RomeClock.GetDayType(DateOnly.FromDateTime(local)),
            Hour = (byte)local.Hour,
        };
    }

    public void Clear()
    {
        lock (_lock) _pending.Clear();
    }

    private sealed class Pending
    {
        public List<EtaPrediction> Items { get; } = [];
        public int Buckets { get; set; }
        public DateTimeOffset Deadline { get; set; }
    }
}

/// <summary>Riga di statistiche: numero di stime, errore tipico, tendenza e quante cadono nell'intervallo.</summary>
public sealed record AccuracyRow(string Label, int Count, double MedianAbsSec, double MeanAbsSec, double BiasSec, double InIntervalPct);

public sealed record AccuracyReport(
    int Days, int Total, IReadOnlyList<AccuracyRow> ByHorizon, IReadOnlyList<AccuracyRow> ByKind,
    IReadOnlyList<AccuracyRow> ByRoute, IReadOnlyList<AccuracyRow> ByHour);

public static class AccuracyReportBuilder
{
    public const int MinPerRoute = 10;

    public static AccuracyReport Build(int days, IReadOnlyList<EtaEvaluation> rows, Func<string, string> lineName)
    {
        var byHorizon = rows.GroupBy(r => EtaAccuracyTracker.Bucket(r.HorizonSec)).OrderBy(g => g.Key)
            .Select(g => Row(HorizonLabel(g.Key), g)).ToList();
        var byKind = rows.GroupBy(r => r.Live).OrderByDescending(g => g.Key)
            .Select(g => Row(g.Key ? "Bus in viaggio" : "Da orario (non ancora partito)", g)).ToList();
        var byRoute = rows.GroupBy(r => r.RouteId).Where(g => g.Count() >= MinPerRoute)
            .Select(g => Row(lineName(g.Key), g))
            .OrderBy(r => r.Label, NaturalComparer.Instance).ToList();
        var byHour = rows.GroupBy(r => HourBand(r.Hour)).OrderBy(g => g.Key)
            .Select(g => Row(HourBandLabel(g.Key), g)).ToList();
        return new AccuracyReport(days, rows.Count, byHorizon, byKind, byRoute, byHour);
    }

    private static AccuracyRow Row(string label, IEnumerable<EtaEvaluation> group)
    {
        var list = group.ToList();
        var abs = list.Select(r => Math.Abs((double)r.ErrorSec)).Order().ToList();
        var median = abs.Count % 2 == 1 ? abs[abs.Count / 2] : (abs[abs.Count / 2 - 1] + abs[abs.Count / 2]) / 2;
        return new AccuracyRow(label, list.Count,
            Math.Round(median),
            Math.Round(abs.Average()),
            Math.Round(list.Average(r => (double)r.ErrorSec)),
            Math.Round(100.0 * list.Count(r => r.InInterval) / list.Count, 1));
    }

    public static string HorizonLabel(int bucket)
    {
        var edges = EtaAccuracyTracker.HorizonEdges;
        var from = bucket == 0 ? 0 : edges[bucket - 1] / 60;
        return bucket >= edges.Length ? $"oltre {from} min" : $"{from}–{edges[bucket] / 60} min";
    }

    private static int HourBand(int hour) => hour switch
    {
        < 6 => 0,
        < 10 => 1,
        < 16 => 2,
        < 20 => 3,
        _ => 4,
    };

    private static string HourBandLabel(int band) => band switch
    {
        0 => "Notte (0–6)",
        1 => "Mattina (6–10)",
        2 => "Giorno (10–16)",
        3 => "Sera (16–20)",
        _ => "Tarda sera (20–24)",
    };
}
