// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

namespace AtacMonitor.Geo;

public static class GeoMath
{
    private const double EarthRadius = 6_371_000d;
    private const double DegToRad = Math.PI / 180d;

    /// <summary>Distanza in metri tra due coordinate (formula dell'emisenoverso).</summary>
    public static double Haversine(double lat1, double lon1, double lat2, double lon2)
    {
        var dLat = (lat2 - lat1) * DegToRad;
        var dLon = (lon2 - lon1) * DegToRad;
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(lat1 * DegToRad) * Math.Cos(lat2 * DegToRad) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * EarthRadius * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    /// <summary>Direzione in gradi (0 = nord, senso orario) da un punto a un altro.</summary>
    public static double Bearing(double lat1, double lon1, double lat2, double lon2)
    {
        var φ1 = lat1 * DegToRad;
        var φ2 = lat2 * DegToRad;
        var Δλ = (lon2 - lon1) * DegToRad;
        var y = Math.Sin(Δλ) * Math.Cos(φ2);
        var x = Math.Cos(φ1) * Math.Sin(φ2) - Math.Sin(φ1) * Math.Cos(φ2) * Math.Cos(Δλ);
        return (Math.Atan2(y, x) / DegToRad + 360) % 360;
    }

    /// <summary>
    /// Proietta un punto sul segmento A-B usando una proiezione equirettangolare locale
    /// (precisa a scala cittadina). Restituisce la frazione lungo il segmento [0,1] e la distanza in metri.
    /// </summary>
    public static (double Fraction, double Distance) ProjectOnSegment(
        double lat, double lon, double aLat, double aLon, double bLat, double bLon)
    {
        var cosLat = Math.Cos(lat * DegToRad);
        var ax = (aLon - lon) * cosLat;
        var ay = aLat - lat;
        var bx = (bLon - lon) * cosLat;
        var by = bLat - lat;
        var dx = bx - ax;
        var dy = by - ay;
        var len2 = dx * dx + dy * dy;
        var t = len2 <= 0 ? 0 : Math.Clamp(-(ax * dx + ay * dy) / len2, 0, 1);
        var px = ax + t * dx;
        var py = ay + t * dy;
        var dist = Math.Sqrt(px * px + py * py) * DegToRad * EarthRadius;
        return (t, dist);
    }
}
