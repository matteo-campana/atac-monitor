// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using Microsoft.Extensions.Options;
using TransitRealtime;

namespace AtacMonitor.Realtime;

/// <summary>Intervallo di tempo di un avviso; un estremo nullo vuol dire "senza limite".</summary>
public readonly record struct AlertPeriod(DateTimeOffset? Start, DateTimeOffset? End)
{
    public bool Contains(DateTimeOffset t) => (Start is null || t >= Start) && (End is null || t < End);
}

/// <summary>Avviso di servizio ATAC (sciopero, deviazione, fermata soppressa…) letto dal feed GTFS-Realtime.</summary>
public sealed record ServiceAlert(
    string Id,
    string Header,
    string? Description,
    string? Url,
    string Cause,
    string Effect,
    string Severity,
    IReadOnlyList<AlertPeriod> ShowPeriods,
    IReadOnlyList<AlertPeriod> ImpactPeriods,
    IReadOnlySet<string> RouteIds,
    IReadOnlySet<string> StopIds,
    bool NetworkWide)
{
    /// <summary>Quanto in anticipo si mostra un avviso futuro (es. sciopero annunciato) se il feed non dice quando.</summary>
    public static readonly TimeSpan Lookahead = TimeSpan.FromHours(48);

    /// <summary>Da mostrare adesso: in corso, oppure annunciato in anticipo.</summary>
    public bool IsVisible(DateTimeOffset now)
    {
        if (ShowPeriods.Count > 0) return ShowPeriods.Any(p => p.Contains(now));
        if (ImpactPeriods.Count == 0) return true;
        return ImpactPeriods.Any(p => p.Contains(now) || (p.Start is { } s && s > now && s - now <= Lookahead));
    }

    /// <summary>Il disservizio non è ancora iniziato: restituisce quando inizia.</summary>
    public DateTimeOffset? UpcomingStart(DateTimeOffset now)
    {
        if (ImpactPeriods.Count == 0 || ImpactPeriods.Any(p => p.Contains(now))) return null;
        return ImpactPeriods.Where(p => p.Start > now).Select(p => p.Start).Min();
    }

    /// <summary>Fine del disservizio in corso, se nota.</summary>
    public DateTimeOffset? CurrentEnd(DateTimeOffset now) =>
        ImpactPeriods.Where(p => p.Contains(now)).Select(p => p.End).FirstOrDefault();
}

public static class ServiceAlertParser
{
    public static List<ServiceAlert> Parse(FeedMessage feed)
    {
        var result = new List<ServiceAlert>();
        foreach (var entity in feed.Entity)
        {
            if (entity.Alert is not { } alert || entity.IsDeleted) continue;
            var header = Text(alert.HeaderText) ?? Text(alert.DescriptionText);
            if (header is null) continue;
            var description = Text(alert.DescriptionText);
            if (description == header) description = null;

            var routes = new HashSet<string>();
            var stops = new HashSet<string>();
            var networkWide = false;
            foreach (var e in alert.InformedEntity)
            {
                var route = e.HasRouteId ? e.RouteId : e.Trip?.HasRouteId == true ? e.Trip.RouteId : null;
                if (!string.IsNullOrEmpty(route)) routes.Add(route);
                if (e.HasStopId && !string.IsNullOrEmpty(e.StopId)) stops.Add(e.StopId);
                // Solo agenzia o tipo di mezzo: riguarda tutta la rete (es. sciopero generale).
                if (string.IsNullOrEmpty(route) && !e.HasStopId && e.Trip is null) networkWide = true;
            }
            if (alert.InformedEntity.Count == 0) networkWide = true;

#pragma warning disable CS0612 // active_period è deprecato ma molti feed usano ancora solo quello
            var legacy = alert.ActivePeriod;
#pragma warning restore CS0612
            var impact = Periods(alert.ImpactPeriod.Count > 0 ? alert.ImpactPeriod : legacy);
            var show = Periods(alert.CommunicationPeriod);

            result.Add(new ServiceAlert(
                string.IsNullOrEmpty(entity.Id) ? header : entity.Id,
                header, description, Text(alert.Url),
                alert.HasCause ? alert.Cause.ToString() : "UnknownCause",
                alert.HasEffect ? alert.Effect.ToString() : "UnknownEffect",
                alert.HasSeverityLevel ? alert.SeverityLevel.ToString() : "UnknownSeverity",
                show, impact, routes, stops, networkWide));
        }
        return result;
    }

    private static List<AlertPeriod> Periods(IEnumerable<TimeRange> ranges) =>
        ranges.Select(r => new AlertPeriod(
            r.HasStart && r.Start > 0 ? DateTimeOffset.FromUnixTimeSeconds((long)r.Start) : null,
            r.HasEnd && r.End > 0 ? DateTimeOffset.FromUnixTimeSeconds((long)r.End) : null)).ToList();

    /// <summary>Testo in italiano se c'è, altrimenti senza lingua, altrimenti il primo disponibile.</summary>
    public static string? Text(TranslatedString? s)
    {
        if (s is null || s.Translation.Count == 0) return null;
        var t = s.Translation.FirstOrDefault(x => x.Language?.StartsWith("it", StringComparison.OrdinalIgnoreCase) == true)
                ?? s.Translation.FirstOrDefault(x => string.IsNullOrEmpty(x.Language))
                ?? s.Translation[0];
        var text = t.Text?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }
}

/// <summary>
/// Legge gli avvisi di servizio ogni 5 minuti, ma solo mentre l'app è in uso (cioè se il feed delle
/// posizioni è stato letto di recente): con nessuno collegato non si contatta Roma Mobilità.
/// </summary>
public sealed class ServiceAlertsService(
    RealtimeService realtime,
    IHttpClientFactory httpFactory,
    IOptions<AppOptions> options,
    ILogger<ServiceAlertsService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ActiveWindow = TimeSpan.FromMinutes(10);

    private volatile IReadOnlyList<ServiceAlert> _alerts = [];
    private readonly SemaphoreSlim _fetchLock = new(1, 1);

    public IReadOnlyList<ServiceAlert> Alerts => _alerts;
    public DateTimeOffset? LastFetch { get; private set; }
    public string? LastError { get; private set; }
    public bool Enabled => !string.IsNullOrWhiteSpace(options.Value.ServiceAlertsUrl);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!Enabled)
        {
            logger.LogInformation("Avvisi di servizio disattivati (Atac__ServiceAlertsUrl vuoto)");
            return;
        }
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var inUse = realtime.LastFetch is { } last && DateTimeOffset.UtcNow - last < ActiveWindow;
                var due = LastFetch is null || DateTimeOffset.UtcNow - LastFetch >= Interval;
                if (inUse && due) await FetchAsync(ct);
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Errore nella lettura degli avvisi");
                await Task.Delay(TimeSpan.FromMinutes(1), ct);
            }
        }
    }

    /// <summary>
    /// Alla prima apertura dell'app gli avvisi non sono ancora stati letti: li legge subito, aspettando
    /// al massimo qualche secondo, così compaiono già nella prima risposta.
    /// </summary>
    public async Task EnsureLoadedAsync(CancellationToken ct)
    {
        if (!Enabled || LastFetch is not null) return;
        try
        {
            // La lettura non dipende dalla richiesta: se il browser chiude, prosegue comunque.
            await FetchAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(3), ct);
        }
        catch (TimeoutException)
        {
            // continua in sottofondo: gli avvisi arriveranno con il prossimo aggiornamento
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Gli avvisi non devono mai impedire di mostrare gli arrivi.
            logger.LogError(ex, "Errore nella lettura degli avvisi");
        }
    }

    private async Task FetchAsync(CancellationToken ct)
    {
        await _fetchLock.WaitAsync(ct);
        try
        {
            if (LastFetch is { } last && DateTimeOffset.UtcNow - last < TimeSpan.FromSeconds(30)) return;
            await FetchCoreAsync(ct);
        }
        finally
        {
            _fetchLock.Release();
        }
    }

    private async Task FetchCoreAsync(CancellationToken ct)
    {
        LastFetch = DateTimeOffset.UtcNow;
        try
        {
            var http = httpFactory.CreateClient("realtime");
            var bytes = await http.GetByteArrayAsync(options.Value.ServiceAlertsUrl, ct);
            var alerts = ServiceAlertParser.Parse(FeedMessage.Parser.ParseFrom(bytes));
            _alerts = alerts;
            if (LastError is not null) logger.LogInformation("Avvisi di servizio di nuovo disponibili");
            LastError = null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or Google.Protobuf.InvalidProtocolBufferException && !ct.IsCancellationRequested)
        {
            // Gli avvisi restano quelli dell'ultima lettura riuscita.
            if (LastError is null) logger.LogWarning("Lettura degli avvisi fallita: {Message}", ex.Message);
            LastError = "Avvisi ATAC non raggiungibili";
        }
    }
}
