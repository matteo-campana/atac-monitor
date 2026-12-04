// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

namespace AtacMonitor;

/// <summary>Configurazione dell'applicazione (sezione "Atac", sovrascrivibile con variabili d'ambiente Atac__Nome).</summary>
public sealed class AppOptions
{
    public const string Section = "Atac";

    /// <summary>Cartella dei dati persistenti: database, modello GTFS, chiavi dei cookie.</summary>
    public string DataDir { get; set; } = "data";

    public string StaticGtfsUrl { get; set; } = "https://romamobilita.it/wp-content/uploads/shared/rome_static_gtfs.zip";
    public string VehiclePositionsUrl { get; set; } = "https://romamobilita.it/wp-content/uploads/shared/rome_rtgtfs_vehicle_positions_feed.pb";

    /// <summary>Ora locale (0-23) in cui controllare se c'è un nuovo GTFS statico.</summary>
    public int GtfsUpdateHour { get; set; } = 4;

    /// <summary>Intervallo di lettura del feed quando nessuno ha l'app aperta (solo se qualcuno segue delle linee). 0 = disattivato.</summary>
    public int BackgroundIntervalSeconds { get; set; } = 60;

    /// <summary>Intervallo minimo tra due letture del feed, anche su richiesta manuale.</summary>
    public int MinFetchIntervalSeconds { get; set; } = 10;

    /// <summary>Giorni di storico dei tempi di percorrenza da conservare.</summary>
    public int HistoryRetentionDays { get; set; } = 42;

    public const string OfficialRepository = "https://github.com/matteo-campana/atac-monitor";

    /// <summary>
    /// Link al codice sorgente mostrato nell'app. La licenza AGPL (art. 13) chiede di offrire il sorgente
    /// a chi usa il servizio via rete: se pubblichi una versione modificata, punta al tuo fork.
    /// </summary>
    public string SourceCodeUrl { get; set; } = OfficialRepository;

    public string? AdminEmail { get; set; }
    public string? AdminPassword { get; set; }

    public string DatabasePath => Path.Combine(DataDir, "app.db");
    public string GtfsDir => Path.Combine(DataDir, "gtfs");
    public string KeysDir => Path.Combine(DataDir, "keys");
}
