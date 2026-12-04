// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using AtacMonitor.Gtfs;
using AtacMonitor.Realtime;
using AtacMonitor.Time;

namespace AtacMonitor.Eta;

/// <summary>Tempo stimato all'arrivo, in secondi a partire da "adesso".</summary>
public readonly record struct EtaResult(double Seconds, double Low, double High, int StopsAway, double Meters, double Pace);

/// <summary>
/// Calcola da zero quando un veicolo arriverà a una fermata: somma i tempi stimati dei tratti
/// che mancano, corretti in base all'andatura reale del veicolo negli ultimi minuti.
/// </summary>
public sealed class EtaCalculator(TravelTimeModel model)
{
    /// <summary>Tempo medio di sosta alla fermata: i tratti si misurano da partenza a partenza.</summary>
    private const double DwellSeconds = 20;
    /// <summary>Oltre questo orizzonte (secondi) l'andatura attuale del bus non dice più nulla.</summary>
    private const double PaceDecaySeconds = 900;

    /// <summary>Stima per un veicolo in servizio. Null se il veicolo ha già superato la fermata.</summary>
    public EtaResult? ForVehicle(GtfsData gtfs, VehicleState vehicle, int targetIndex, DateTimeOffset now)
    {
        var pattern = gtfs.Patterns[vehicle.PatternIdx];
        if (targetIndex < 0 || targetIndex >= pattern.Stops.Length) return null;
        var along = vehicle.Along;
        if (along > pattern.StopDist[targetIndex] + VehicleTracker.DepartureMargin) return null;

        // Al capolinea in attesa della partenza da orario.
        var start = vehicle.Timestamp;
        if (vehicle.ScheduledStart is { } scheduled && along <= pattern.StopDist[0] + 30 && scheduled > start)
            start = scheduled;

        var pace = start == vehicle.Timestamp ? Pace(gtfs, vehicle, pattern) : 1;
        var travel = Travel(gtfs, pattern, along, targetIndex, start, pace);
        var offset = (start - now).TotalSeconds; // negativo: la posizione è vecchia di qualche secondo
        var ageSpread = Math.Max(0, (now - vehicle.Timestamp).TotalSeconds) * 0.3;

        return new EtaResult(
            Math.Max(0, travel.Mean + offset),
            Math.Max(0, travel.Low + offset - ageSpread),
            Math.Max(0, travel.High + offset + ageSpread),
            StopsAway(pattern, along, targetIndex),
            Math.Max(0, pattern.StopDist[targetIndex] - along),
            pace);
    }

    /// <summary>Stima per una corsa non ancora partita dal capolinea.</summary>
    public EtaResult ForScheduledTrip(GtfsData gtfs, Pattern pattern, DateTimeOffset departure, int targetIndex, DateTimeOffset now)
    {
        var travel = Travel(gtfs, pattern, pattern.StopDist[0], targetIndex, departure, 1);
        var offset = (departure - now).TotalSeconds;
        // Le partenze dal capolinea possono slittare: si allarga l'intervallo verso l'alto.
        return new EtaResult(
            Math.Max(0, travel.Mean + offset),
            Math.Max(0, travel.Low + offset - 60),
            Math.Max(0, travel.High + offset + 180),
            targetIndex,
            pattern.StopDist[targetIndex] - pattern.StopDist[0],
            1);
    }

    private (double Mean, double Low, double High) Travel(
        GtfsData gtfs, Pattern pattern, double along, int targetIndex, DateTimeOffset start, double pace)
    {
        double mean = 0, low = 0, high = 0;
        var startLocal = RomeClock.ToLocal(start);
        var dayType = RomeClock.GetDayType(DateOnly.FromDateTime(startLocal));
        var weight = PaceWeight(pace);

        for (var i = 0; i < targetIndex; i++)
        {
            var segStart = pattern.StopDist[i];
            var segEnd = pattern.StopDist[i + 1];
            if (along >= segEnd) continue;
            var length = segEnd - segStart;
            var fraction = length < 1 || along <= segStart ? 1 : (segEnd - along) / length;

            var hour = startLocal.AddSeconds(mean).Hour;
            var est = model.Estimate(gtfs, pattern, i, dayType, hour);
            var factor = 1 + (pace - 1) * weight * Math.Exp(-mean / PaceDecaySeconds);
            mean += est.Mean * fraction * factor;
            low += est.Low * fraction * Math.Min(factor, 1 + (factor - 1) * 0.5);
            high += est.High * fraction * Math.Max(factor, 1);
        }

        // Il tempo del tratto finisce alla partenza dalla fermata: per l'arrivo si toglie la sosta.
        if (targetIndex > 0 && along < pattern.StopDist[targetIndex] - 30)
        {
            mean = Math.Max(0, mean - DwellSeconds);
            low = Math.Max(0, low - DwellSeconds);
            high = Math.Max(0, high - DwellSeconds * 0.5);
        }
        return (mean, Math.Min(low, mean), Math.Max(high, mean));
    }

    private static double PaceWeight(double pace) => Math.Abs(pace - 1) < 0.01 ? 0 : 0.7;

    /// <summary>
    /// Rapporto tra il tempo impiegato davvero negli ultimi minuti e quello previsto per la stessa distanza:
    /// &gt;1 se il bus va più lento del solito (traffico), &lt;1 se più veloce.
    /// </summary>
    public double Pace(GtfsData gtfs, VehicleState vehicle, Pattern pattern)
    {
        var track = vehicle.Track;
        if (track.Count < 2) return 1;
        var last = track[^1];
        // Punto più vecchio entro 10 minuti, ma almeno 2 minuti fa.
        (DateTimeOffset Time, double Along)? first = null;
        foreach (var p in track)
        {
            var age = (last.Time - p.Time).TotalSeconds;
            if (age is <= 600 and >= 120) { first = p; break; }
        }
        if (first is not { } f) return 1;
        if (f.Along <= pattern.StopDist[0] + 30) return 1; // fermo al capolinea: non è traffico

        var elapsed = (last.Time - f.Time).TotalSeconds;
        var expected = ExpectedBetween(gtfs, pattern, f.Along, last.Along, f.Time);
        if (expected < 30)
        {
            // Quasi fermo da minuti: andatura lenta, ma con un limite.
            return elapsed > 180 ? 1.8 : 1;
        }
        var ratio = Math.Clamp(elapsed / expected, 0.6, 2.2);
        // Con poco tempo osservato la correzione è parziale.
        var confidence = Math.Min(1, elapsed / 600);
        return 1 + (ratio - 1) * confidence;
    }

    private double ExpectedBetween(GtfsData gtfs, Pattern pattern, double from, double to, DateTimeOffset at)
    {
        var local = RomeClock.ToLocal(at);
        var dayType = RomeClock.GetDayType(DateOnly.FromDateTime(local));
        double total = 0;
        for (var i = 0; i < pattern.Stops.Length - 1; i++)
        {
            double a = pattern.StopDist[i], b = pattern.StopDist[i + 1];
            var overlap = Math.Min(b, to) - Math.Max(a, from);
            if (overlap <= 0 || b - a < 1) continue;
            total += model.Estimate(gtfs, pattern, i, dayType, local.Hour).Mean * overlap / (b - a);
        }
        return total;
    }

    /// <summary>Fermate ancora da fare, inclusa quella di destinazione (0 = è già alla fermata).</summary>
    private static int StopsAway(Pattern pattern, double along, int targetIndex)
    {
        if (along >= pattern.StopDist[targetIndex] - 30) return 0;
        var count = 0;
        for (var i = 0; i <= targetIndex; i++)
            if (pattern.StopDist[i] + VehicleTracker.DepartureMargin > along) count++;
        return count;
    }

    /// <summary>
    /// Indice della fermata nel percorso a cui si riferisce la stima: la prima occorrenza
    /// non ancora superata (per le linee ad anello la stessa fermata può comparire due volte).
    /// </summary>
    public static int TargetIndex(Pattern pattern, int stopIdx, double along)
    {
        for (var i = 0; i < pattern.Stops.Length; i++)
            if (pattern.Stops[i] == stopIdx && pattern.StopDist[i] + VehicleTracker.DepartureMargin >= along)
                return i;
        return -1;
    }
}
