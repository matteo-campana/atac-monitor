// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

namespace AtacMonitor.Time;

public enum DayType : byte
{
    Feriale = 0,
    Sabato = 1,
    Festivo = 2,
}

/// <summary>Ora locale di Roma, tipo di giorno e festività italiane.</summary>
public static class RomeClock
{
    public static readonly TimeZoneInfo Zone = FindZone();

    private static TimeZoneInfo FindZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Europe/Rome"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time"); }
    }

    public static DateTime ToLocal(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, Zone).DateTime;

    /// <summary>Istante corrispondente a mezzanotte (ora locale) + secondi, come negli orari GTFS (anche oltre le 24:00).</summary>
    public static DateTimeOffset ServiceTime(DateOnly serviceDate, int secondsAfterMidnight)
    {
        // GTFS: i tempi sono misurati da "mezzogiorno meno 12 ore", che coincide con la mezzanotte salvo i cambi d'ora.
        var noon = serviceDate.ToDateTime(new TimeOnly(12, 0));
        var noonOffset = Zone.GetUtcOffset(noon);
        var noonInstant = new DateTimeOffset(noon, noonOffset);
        return noonInstant.AddHours(-12).AddSeconds(secondsAfterMidnight);
    }

    public static DayType GetDayType(DateOnly date)
    {
        if (IsHoliday(date) || date.DayOfWeek == DayOfWeek.Sunday) return DayType.Festivo;
        return date.DayOfWeek == DayOfWeek.Saturday ? DayType.Sabato : DayType.Feriale;
    }

    public static bool IsHoliday(DateOnly date)
    {
        switch (date.Month, date.Day)
        {
            case (1, 1):   // Capodanno
            case (1, 6):   // Epifania
            case (4, 25):  // Liberazione
            case (5, 1):   // Festa del lavoro
            case (6, 2):   // Festa della Repubblica
            case (6, 29):  // Santi Pietro e Paolo (patroni di Roma)
            case (8, 15):  // Ferragosto
            case (11, 1):  // Ognissanti
            case (12, 8):  // Immacolata
            case (12, 25): // Natale
            case (12, 26): // Santo Stefano
                return true;
        }
        var easter = EasterSunday(date.Year);
        return date == easter || date == easter.AddDays(1);
    }

    /// <summary>Algoritmo di Meeus/Jones/Butcher per la Pasqua gregoriana.</summary>
    public static DateOnly EasterSunday(int year)
    {
        int a = year % 19, b = year / 100, c = year % 100, d = b / 4, e = b % 4;
        int f = (b + 8) / 25, g = (b - f + 1) / 3, h = (19 * a + b - d - g + 15) % 30;
        int i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7;
        int m = (a + 11 * h + 22 * l) / 451;
        int month = (h + l - 7 * m + 114) / 31;
        int day = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(year, month, day);
    }
}
