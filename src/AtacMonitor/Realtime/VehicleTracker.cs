// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using AtacMonitor.Gtfs;
using AtacMonitor.Time;
using TransitRealtime;

namespace AtacMonitor.Realtime;

/// <summary>Stato di un veicolo in servizio, collocato lungo il tracciato della sua corsa.</summary>
public sealed class VehicleState
{
    public required string VehicleId { get; init; }
    public required string Label { get; init; }
    public required string TripId { get; init; }
    public required int TripIdx { get; init; }
    public required int PatternIdx { get; init; }
    public required int RouteIdx { get; init; }
    public required byte Direction { get; init; }
    /// <summary>Partenza da orario della corsa, se il feed la indica.</summary>
    public DateTimeOffset? ScheduledStart { get; init; }

    public double Lat { get; set; }
    public double Lon { get; set; }
    public double Bearing { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    public DateTimeOffset LastSeen { get; set; }
    /// <summary>Metri percorsi lungo il tracciato (mai decrescenti).</summary>
    public double Along { get; set; }
    /// <summary>Distanza della posizione GPS dal tracciato: se alta, il bus è in deviazione.</summary>
    public double OffRouteMeters { get; set; }
    public string? Occupancy { get; set; }

    /// <summary>Posizioni recenti (istante, metri lungo il tracciato), per stimare l'andatura.</summary>
    public List<(DateTimeOffset Time, double Along)> Track { get; } = [];

    public int LastCrossedIndex { get; set; } = -1;
    public DateTimeOffset LastCrossedTime { get; set; }
    public bool LastCrossedReliable { get; set; }

    public bool OffRoute => OffRouteMeters > 150;
}

/// <summary>
/// Passaggio di un veicolo da una fermata (istante in cui la lascia). Reliable è falso se l'istante è stato
/// interpolato su un intervallo troppo lungo o con il veicolo fuori percorso.
/// </summary>
public sealed record StopPassage(
    int StopIdx, int RouteIdx, int PatternIdx, byte Direction, string TripId, string VehicleLabel, DateTimeOffset Time, bool Reliable = true);

/// <summary>Tempo osservato tra la partenza da una fermata e la partenza dalla successiva.</summary>
public sealed record SegmentSample(
    string FromStopId, string ToStopId, string RouteId, DateTimeOffset DepartedAt, DayType DayType, int Hour, double Seconds);

public sealed record TrackerUpdate(IReadOnlyList<StopPassage> Passages, IReadOnlyList<SegmentSample> Samples);

/// <summary>
/// Segue i veicoli tra una lettura del feed e l'altra: li colloca sul tracciato, rileva quando
/// passano dalle fermate e misura i tempi reali tra fermate consecutive.
/// </summary>
public sealed class VehicleTracker
{
    /// <summary>Un bus "lascia" la fermata quando la supera di questi metri.</summary>
    public const double DepartureMargin = 20;
    /// <summary>Intervallo massimo tra due posizioni per considerare affidabile un tempo interpolato.</summary>
    private static readonly TimeSpan MaxInterpolationGap = TimeSpan.FromSeconds(150);
    private static readonly TimeSpan TrackWindow = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan MaxPositionAge = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ForgetAfter = TimeSpan.FromMinutes(3);

    private readonly Dictionary<string, VehicleState> _vehicles = [];
    private readonly Lock _lock = new();

    public IReadOnlyList<VehicleState> Snapshot()
    {
        lock (_lock) return _vehicles.Values.ToList();
    }

    public void Clear()
    {
        lock (_lock) _vehicles.Clear();
    }

    public TrackerUpdate Process(FeedMessage feed, GtfsData gtfs, DateTimeOffset now)
    {
        var passages = new List<StopPassage>();
        var samples = new List<SegmentSample>();
        lock (_lock)
        {
            foreach (var entity in feed.Entity)
            {
                if (entity.Vehicle is not { } vp || vp.Position is null || vp.Trip is null) continue;
                var tripId = vp.Trip.TripId;
                if (string.IsNullOrEmpty(tripId) || !gtfs.TripIndex.TryGetValue(tripId, out var tripIdx)) continue;
                var timestamp = vp.HasTimestamp ? DateTimeOffset.FromUnixTimeSeconds((long)vp.Timestamp) : now;
                if (now - timestamp > MaxPositionAge) continue;

                var vehicleId = vp.Vehicle?.Id is { Length: > 0 } vid ? vid : entity.Id;
                var trip = gtfs.Trips[tripIdx];
                var pattern = gtfs.Patterns[trip.PatternIdx];

                if (!_vehicles.TryGetValue(vehicleId, out var state) || state.TripId != tripId)
                {
                    state = new VehicleState
                    {
                        VehicleId = vehicleId,
                        Label = vp.Vehicle?.Label is { Length: > 0 } label ? label : vehicleId,
                        TripId = tripId,
                        TripIdx = tripIdx,
                        PatternIdx = trip.PatternIdx,
                        RouteIdx = pattern.RouteIdx,
                        Direction = pattern.Direction,
                        ScheduledStart = ParseStart(vp.Trip),
                    };
                    _vehicles[vehicleId] = state;
                    Locate(state, vp, gtfs, pattern, isNew: true);
                    state.Timestamp = timestamp;
                    state.Track.Add((timestamp, state.Along));
                }
                else if (timestamp > state.Timestamp)
                {
                    var previous = (state.Timestamp, state.Along);
                    Locate(state, vp, gtfs, pattern, isNew: false);
                    state.Timestamp = timestamp;
                    DetectCrossings(state, previous, (timestamp, state.Along), gtfs, pattern, passages, samples);
                    state.Track.Add((timestamp, state.Along));
                    state.Track.RemoveAll(p => timestamp - p.Time > TrackWindow);
                }

                state.LastSeen = now;
                state.Occupancy = vp.HasOccupancyStatus ? vp.OccupancyStatus.ToString() : null;
            }

            foreach (var id in _vehicles.Where(kv => now - kv.Value.LastSeen > ForgetAfter).Select(kv => kv.Key).ToList())
                _vehicles.Remove(id);
        }
        return new TrackerUpdate(passages, samples);
    }

    /// <summary>Colloca il veicolo sul tracciato usando la fermata indicata dal feed come suggerimento.</summary>
    private static void Locate(VehicleState state, VehiclePosition vp, GtfsData gtfs, Pattern pattern, bool isNew)
    {
        var shape = gtfs.Shapes[pattern.ShapeIdx];
        double lat = vp.Position.Latitude, lon = vp.Position.Longitude;
        state.Lat = lat;
        state.Lon = lon;

        // Prossima fermata secondo il feed.
        var next = -1;
        if (vp.HasCurrentStopSequence) next = pattern.IndexOfSequence((int)vp.CurrentStopSequence);
        if (next < 0 && vp.HasStopId && gtfs.StopIndex.TryGetValue(vp.StopId, out var stopIdx))
            next = pattern.IndexOfStop(stopIdx, Math.Max(0, state.LastCrossedIndex));

        double from, to;
        if (next >= 0)
        {
            var stoppedAt = vp.HasCurrentStatus && vp.CurrentStatus == VehiclePosition.Types.VehicleStopStatus.StoppedAt;
            from = pattern.StopDist[stoppedAt ? next : Math.Max(0, next - 1)] - 150;
            to = pattern.StopDist[next] + 150;
        }
        else if (!isNew)
        {
            from = state.Along - 300;
            to = state.Along + 4000;
        }
        else
        {
            from = 0;
            to = double.MaxValue;
        }

        var (along, offset) = shape.Project(lat, lon, from, to);
        if (offset > 150)
        {
            // Il suggerimento potrebbe essere sbagliato: si riprova su tutto il tracciato.
            var full = isNew ? shape.Project(lat, lon) : shape.Project(lat, lon, state.Along - 300);
            if (full.Offset < offset) (along, offset) = full;
        }
        if (offset > 150 && next > 0)
        {
            // In deviazione: lo si considera tra la fermata precedente e la prossima.
            along = pattern.StopDist[next - 1];
        }

        state.OffRouteMeters = offset;
        if (isNew)
        {
            state.Along = along;
            // Fermate già alle spalle: non generano passaggi.
            state.LastCrossedIndex = LastIndexBehind(pattern, along);
            state.LastCrossedReliable = false;
        }
        else if (along > state.Along)
        {
            // Gli arretramenti sono rumore GPS o errori di proiezione: la posizione lungo il tracciato non torna mai indietro.
            state.Along = along;
        }

        state.Bearing = state.OffRoute && vp.Position.HasBearing ? vp.Position.Bearing : shape.BearingAt(state.Along);
    }

    private static int LastIndexBehind(Pattern pattern, double along)
    {
        var last = -1;
        for (var i = 0; i < pattern.StopDist.Length; i++)
            if (CrossingThreshold(pattern, i) <= along) last = i;
        return last;
    }

    public static double CrossingThreshold(Pattern pattern, int index) =>
        index == pattern.StopDist.Length - 1
            ? pattern.StopDist[index] - 10 // al capolinea conta l'arrivo
            : pattern.StopDist[index] + DepartureMargin;

    private static void DetectCrossings(
        VehicleState state,
        (DateTimeOffset Time, double Along) prev,
        (DateTimeOffset Time, double Along) cur,
        GtfsData gtfs,
        Pattern pattern,
        List<StopPassage> passages,
        List<SegmentSample> samples)
    {
        if (cur.Along <= prev.Along) return;
        var gap = cur.Time - prev.Time;
        var reliable = gap <= MaxInterpolationGap && !state.OffRoute;
        var speed = (cur.Along - prev.Along) / Math.Max(1, gap.TotalSeconds);
        if (speed > 30) reliable = false; // oltre 100 km/h: salto di proiezione

        for (var i = state.LastCrossedIndex + 1; i < pattern.Stops.Length; i++)
        {
            var threshold = CrossingThreshold(pattern, i);
            if (threshold > cur.Along) break;
            if (threshold <= prev.Along)
            {
                // Già superata prima (es. primo rilevamento): si allinea senza generare dati.
                state.LastCrossedIndex = i;
                state.LastCrossedReliable = false;
                continue;
            }

            var fraction = (threshold - prev.Along) / (cur.Along - prev.Along);
            var time = prev.Time + TimeSpan.FromSeconds(gap.TotalSeconds * fraction);
            passages.Add(new StopPassage(pattern.Stops[i], pattern.RouteIdx, pattern.Index, pattern.Direction, state.TripId, state.Label, time, reliable));

            if (reliable && state.LastCrossedReliable && state.LastCrossedIndex == i - 1 && i - 1 >= 0)
            {
                var seconds = (time - state.LastCrossedTime).TotalSeconds;
                if (seconds is >= 5 and <= 1800)
                {
                    var local = RomeClock.ToLocal(state.LastCrossedTime);
                    samples.Add(new SegmentSample(
                        gtfs.Stops[pattern.Stops[i - 1]].Id,
                        gtfs.Stops[pattern.Stops[i]].Id,
                        gtfs.Routes[pattern.RouteIdx].Id,
                        state.LastCrossedTime,
                        RomeClock.GetDayType(DateOnly.FromDateTime(local)),
                        local.Hour,
                        seconds));
                }
            }

            state.LastCrossedIndex = i;
            state.LastCrossedTime = time;
            state.LastCrossedReliable = reliable;
        }
    }

    private static DateTimeOffset? ParseStart(TripDescriptor trip)
    {
        if (!trip.HasStartDate || !trip.HasStartTime) return null;
        if (!DateOnly.TryParseExact(trip.StartDate, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return null;
        var secs = GtfsImporter.ParseTime(trip.StartTime);
        return secs < 0 ? null : RomeClock.ServiceTime(date, secs);
    }
}
