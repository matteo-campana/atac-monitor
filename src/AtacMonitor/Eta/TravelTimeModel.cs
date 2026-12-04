// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using AtacMonitor.Gtfs;
using AtacMonitor.Realtime;
using AtacMonitor.Time;

namespace AtacMonitor.Eta;

/// <summary>Stima del tempo di un tratto: valore centrale e intervallo plausibile, in secondi.</summary>
public readonly record struct SegmentEstimate(double Mean, double Low, double High, int Samples);

/// <summary>
/// Tempi di percorrenza tra fermate consecutive. Combina i tempi reali osservati
/// (per tipo di giorno e ora) con quelli dell'orario, che fanno da base finché lo storico è scarso.
/// </summary>
public sealed class TravelTimeModel
{
    /// <summary>Peso dell'orario, espresso in "osservazioni equivalenti".</summary>
    private const double PriorWeight = 4;
    private const int SamplesPerSlot = 40;
    private const int MinSamplesPerSlot = 6;

    private readonly Dictionary<(string From, string To), Dictionary<int, Ring>> _history = [];
    private readonly Lock _lock = new();

    public int SegmentCount { get { lock (_lock) return _history.Count; } }

    public void Add(SegmentSample sample) =>
        Add(sample.FromStopId, sample.ToStopId, sample.DayType, sample.Hour, sample.Seconds);

    public void Add(string from, string to, DayType dayType, int hour, double seconds)
    {
        lock (_lock)
        {
            if (!_history.TryGetValue((from, to), out var slots))
                _history[(from, to)] = slots = [];
            var key = Pattern.ScheduleKey(dayType, hour);
            if (!slots.TryGetValue(key, out var ring))
                slots[key] = ring = new Ring(SamplesPerSlot);
            ring.Add((float)seconds);
        }
    }

    /// <summary>Stima il tempo del tratto tra la fermata <paramref name="index"/> e la successiva del percorso.</summary>
    public SegmentEstimate Estimate(GtfsData gtfs, Pattern pattern, int index, DayType dayType, int hour)
    {
        var scheduled = Scheduled(gtfs, pattern, index, dayType, hour);

        float[] samples;
        lock (_lock)
        {
            var from = gtfs.Stops[pattern.Stops[index]].Id;
            var to = gtfs.Stops[pattern.Stops[index + 1]].Id;
            samples = Collect(from, to, dayType, hour);
        }

        if (samples.Length < 3)
            return new SegmentEstimate(scheduled, scheduled * 0.85, scheduled * 1.3, samples.Length);

        Array.Sort(samples);
        var n = samples.Length;
        var median = Quantile(samples, 0.5);
        var low = Quantile(samples, 0.2);
        var high = Quantile(samples, 0.8);
        return new SegmentEstimate(
            (n * median + PriorWeight * scheduled) / (n + PriorWeight),
            (n * low + PriorWeight * scheduled * 0.85) / (n + PriorWeight),
            (n * high + PriorWeight * scheduled * 1.3) / (n + PriorWeight),
            n);
    }

    private float[] Collect(string from, string to, DayType dayType, int hour)
    {
        if (!_history.TryGetValue((from, to), out var slots)) return [];
        var list = new List<float>();
        if (slots.TryGetValue(Pattern.ScheduleKey(dayType, hour), out var ring)) ring.CopyTo(list);
        if (list.Count < MinSamplesPerSlot)
        {
            // Poche osservazioni in quest'ora: si aggiungono le ore vicine.
            foreach (var h in new[] { (hour + 23) % 24, (hour + 1) % 24 })
                if (slots.TryGetValue(Pattern.ScheduleKey(dayType, h), out var near)) near.CopyTo(list);
        }
        return list.ToArray();
    }

    /// <summary>Tempo da orario del tratto, cercando l'ora più vicina con corse; in mancanza, stima da distanza.</summary>
    public static double Scheduled(GtfsData gtfs, Pattern pattern, int index, DayType dayType, int hour)
    {
        for (var delta = 0; delta <= 4; delta++)
        {
            foreach (var h in delta == 0 ? [hour] : new[] { (hour + 24 - delta) % 24, (hour + delta) % 24 })
            {
                if (pattern.ScheduledSegments.TryGetValue(Pattern.ScheduleKey(dayType, h), out var segs)
                    && index < segs.Length && !float.IsNaN(segs[index]))
                    return Math.Max(segs[index], 10);
            }
        }
        foreach (DayType other in Enum.GetValues<DayType>())
        {
            if (other == dayType) continue;
            if (pattern.ScheduledSegments.TryGetValue(Pattern.ScheduleKey(other, hour), out var segs)
                && index < segs.Length && !float.IsNaN(segs[index]))
                return Math.Max(segs[index], 10);
        }
        // Nessun orario: velocità commerciale media di Roma (~15 km/h per i bus, ~14 per i tram).
        var distance = pattern.StopDist[index + 1] - pattern.StopDist[index];
        var speed = gtfs.Routes[pattern.RouteIdx].Kind == RouteKind.Tram ? 3.9 : 4.2;
        return Math.Max(distance / speed, 10);
    }

    private static double Quantile(float[] sorted, double q)
    {
        var pos = (sorted.Length - 1) * q;
        var lo = (int)Math.Floor(pos);
        var hi = (int)Math.Ceiling(pos);
        return sorted[lo] + (sorted[hi] - sorted[lo]) * (pos - lo);
    }

    private sealed class Ring(int capacity)
    {
        private readonly float[] _items = new float[capacity];
        private int _count;
        private int _next;

        public void Add(float value)
        {
            _items[_next] = value;
            _next = (_next + 1) % _items.Length;
            _count = Math.Min(_count + 1, _items.Length);
        }

        public void CopyTo(List<float> list)
        {
            for (var i = 0; i < _count; i++) list.Add(_items[i]);
        }
    }
}
