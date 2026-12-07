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

    /// <summary>Feed GTFS-Realtime degli avvisi di servizio (scioperi, deviazioni…). Vuoto = avvisi disattivati.</summary>
    public string? ServiceAlertsUrl { get; set; } = "https://romamobilita.it/wp-content/uploads/shared/rome_rtgtfs_service_alerts_feed.pb";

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

    /// <summary>Statistiche d'uso con Umami (facoltative): indirizzo dello script di tracciamento.</summary>
    public string? UmamiScriptUrl { get; set; }

    /// <summary>Id del sito creato nella dashboard di Umami.</summary>
    public string? UmamiWebsiteId { get; set; }

    /// <summary>Configurazione di Umami se entrambi i valori sono validi, altrimenti null (statistiche spente).</summary>
    public UmamiSettings? Umami => UmamiSettings.From(UmamiScriptUrl, UmamiWebsiteId);

    /// <summary>Indirizzo pubblico dell'app (es. https://bus.tuodominio.it), usato nei link delle email.
    /// Vuoto = quello con cui l'amministratore ha aperto il pannello.</summary>
    public string? PublicUrl { get; set; }

    /// <summary>Invio delle email con Mailgun (facoltativo): chiave API privata dell'account.</summary>
    public string? MailgunApiKey { get; set; }

    /// <summary>Dominio di invio verificato su Mailgun (es. mg.tuodominio.it).</summary>
    public string? MailgunDomain { get; set; }

    /// <summary>Regione dell'account Mailgun: "eu" o "us" (default).</summary>
    public string? MailgunRegion { get; set; }

    /// <summary>Mittente delle email, es. "Bus Roma &lt;inviti@tuodominio.it&gt;". Vuoto = Bus Roma &lt;noreply@dominio&gt;.</summary>
    public string? MailFrom { get; set; }

    /// <summary>Configurazione di Mailgun se i valori sono validi, altrimenti null (invio email spento).</summary>
    public Mail.MailgunSettings? Mailgun => Mail.MailgunSettings.From(MailgunApiKey, MailgunDomain, MailgunRegion, MailFrom);

    /// <summary>PublicUrl se è un indirizzo http/https valido (senza barra finale), altrimenti null.</summary>
    public string? PublicBaseUrl =>
        Uri.TryCreate(PublicUrl?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" && string.IsNullOrEmpty(uri.Query)
            ? uri.GetLeftPart(UriPartial.Path).TrimEnd('/')
            : null;

    public string DatabasePath => Path.Combine(DataDir, "app.db");
    public string GtfsDir => Path.Combine(DataDir, "gtfs");
    public string KeysDir => Path.Combine(DataDir, "keys");
}

/// <summary>Script di Umami da caricare nelle pagine e origine da autorizzare nella Content-Security-Policy.</summary>
public sealed record UmamiSettings(string ScriptUrl, string WebsiteId, string Origin)
{
    public static UmamiSettings? From(string? scriptUrl, string? websiteId)
    {
        if (string.IsNullOrWhiteSpace(scriptUrl) || string.IsNullOrWhiteSpace(websiteId)) return null;
        if (!Uri.TryCreate(scriptUrl.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http")) return null;
        if (!Guid.TryParse(websiteId.Trim(), out var id)) return null;
        // L'origine (schema, host e porta) è anche quella a cui lo script invia i dati.
        return new UmamiSettings(uri.AbsoluteUri, id.ToString(), uri.GetLeftPart(UriPartial.Authority));
    }
}
