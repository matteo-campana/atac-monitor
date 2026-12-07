// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Concurrent;
using AtacMonitor.Data;
using AtacMonitor.Eta;
using AtacMonitor.Gtfs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TransitRealtime;

namespace AtacMonitor.Realtime;

/// <summary>
/// Legge il feed delle posizioni: all'intervallo scelto da chi ha l'app aperta, ogni minuto in sottofondo
/// se qualcuno segue delle linee (per costruire lo storico), oppure su richiesta.
/// </summary>
public sealed class RealtimeService(
    GtfsStore gtfs,
    VehicleTracker tracker,
    TravelTimeModel model,
    EtaAccuracyTracker accuracy,
    IHttpClientFactory httpFactory,
    IServiceScopeFactory scopes,
    IOptions<AppOptions> options,
    ILogger<RealtimeService> logger) : BackgroundService
{
    private static readonly TimeSpan PassageMemory = TimeSpan.FromMinutes(45);
    private static readonly TimeSpan FollowedRefresh = TimeSpan.FromMinutes(2);

    private readonly AppOptions _options = options.Value;
    private readonly ConcurrentDictionary<string, (int IntervalSeconds, DateTimeOffset Expires)> _clients = new();
    private readonly SemaphoreSlim _fetchLock = new(1, 1);
    private readonly SemaphoreSlim _wake = new(0, int.MaxValue);
    private readonly List<StopPassage> _passages = [];
    private readonly Lock _passagesLock = new();

    private HashSet<string> _followedRoutes = [];
    private DateTimeOffset _followedLoadedAt = DateTimeOffset.MinValue;

    public DateTimeOffset? LastFetch { get; private set; }
    public DateTimeOffset? FeedTimestamp { get; private set; }
    public string? LastError { get; private set; }
    public long SamplesRecorded { get; private set; }

    /// <summary>Registra un client con l'app aperta e l'intervallo che ha scelto (0 = solo manuale).</summary>
    public void Touch(string clientId, int intervalSeconds)
    {
        var interval = intervalSeconds <= 0 ? 0 : Math.Max(intervalSeconds, _options.MinFetchIntervalSeconds);
        var ttl = TimeSpan.FromSeconds(Math.Max(interval, 30) * 2 + 20);
        var isNew = !_clients.ContainsKey(clientId);
        _clients[clientId] = (interval, DateTimeOffset.UtcNow + ttl);
        if (isNew) _wake.Release();
    }

    public void FollowedRoutesChanged()
    {
        _followedLoadedAt = DateTimeOffset.MinValue;
        _wake.Release();
    }

    /// <summary>Aggiorna subito, a meno che l'ultima lettura sia troppo recente.</summary>
    public async Task RefreshNowAsync(CancellationToken ct)
    {
        if (LastFetch is { } last && DateTimeOffset.UtcNow - last < TimeSpan.FromSeconds(_options.MinFetchIntervalSeconds))
            return;
        await FetchAsync(ct);
    }

    /// <summary>Quando avverrà la prossima lettura automatica (null se nessuna è prevista).</summary>
    public DateTimeOffset? NextFetch
    {
        get
        {
            var interval = DesiredInterval();
            return interval is null || LastFetch is null ? null : LastFetch + interval;
        }
    }

    public IReadOnlyList<StopPassage> RecentPassages(int stopIdx, DateTimeOffset since)
    {
        lock (_passagesLock)
            return _passages.Where(p => p.StopIdx == stopIdx && p.Time >= since).ToList();
    }

    private TimeSpan? DesiredInterval()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var (id, c) in _clients)
            if (c.Expires < now) _clients.TryRemove(id, out _);

        var active = _clients.Values.Where(c => c.IntervalSeconds > 0).Select(c => c.IntervalSeconds).ToList();
        if (active.Count > 0) return TimeSpan.FromSeconds(active.Min());
        if (_options.BackgroundIntervalSeconds > 0 && _followedRoutes.Count > 0)
            return TimeSpan.FromSeconds(Math.Max(_options.BackgroundIntervalSeconds, _options.MinFetchIntervalSeconds));
        return null;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        // Con un nuovo GTFS gli indici di corse e fermate cambiano: si riparte da zero.
        gtfs.Replaced += _ =>
        {
            tracker.Clear();
            accuracy.Clear();
            lock (_passagesLock) _passages.Clear();
        };
        await LoadHistoryAsync(ct);
        var lastPrune = DateTimeOffset.UtcNow;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (DateTimeOffset.UtcNow - _followedLoadedAt > FollowedRefresh)
                    await LoadFollowedRoutesAsync(ct);
                if (DateTimeOffset.UtcNow - lastPrune > TimeSpan.FromDays(1))
                {
                    await PruneHistoryAsync(ct);
                    lastPrune = DateTimeOffset.UtcNow;
                }

                var interval = DesiredInterval();
                TimeSpan wait;
                if (!gtfs.IsReady || interval is null)
                {
                    wait = TimeSpan.FromSeconds(30);
                }
                else
                {
                    var due = (LastFetch ?? DateTimeOffset.MinValue) + interval.Value;
                    wait = due - DateTimeOffset.UtcNow;
                    if (wait <= TimeSpan.Zero)
                    {
                        await FetchAsync(ct);
                        continue;
                    }
                }
                // Si sveglia prima se arriva un nuovo client o cambiano le linee seguite.
                await _wake.WaitAsync(wait < TimeSpan.FromSeconds(30) ? wait : TimeSpan.FromSeconds(30), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Errore nel ciclo di aggiornamento");
                await Task.Delay(TimeSpan.FromSeconds(10), ct);
            }
        }
    }

    private async Task FetchAsync(CancellationToken ct)
    {
        var data = gtfs.Current;
        if (data is null) return;

        await _fetchLock.WaitAsync(ct);
        try
        {
            // Un'altra richiesta potrebbe aver appena aggiornato.
            if (LastFetch is { } last && DateTimeOffset.UtcNow - last < TimeSpan.FromSeconds(3)) return;

            var http = httpFactory.CreateClient("realtime");
            FeedMessage feed;
            try
            {
                var bytes = await http.GetByteArrayAsync(_options.VehiclePositionsUrl, ct);
                feed = FeedMessage.Parser.ParseFrom(bytes);
                LastError = null;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or Google.Protobuf.InvalidProtocolBufferException && !ct.IsCancellationRequested)
            {
                LastError = "Feed ATAC non raggiungibile";
                logger.LogWarning("Lettura del feed fallita: {Message}", ex.Message);
                LastFetch = DateTimeOffset.UtcNow; // si riprova al prossimo intervallo
                return;
            }

            var now = DateTimeOffset.UtcNow;
            LastFetch = now;
            FeedTimestamp = feed.Header?.HasTimestamp == true ? DateTimeOffset.FromUnixTimeSeconds((long)feed.Header.Timestamp) : now;
            var update = tracker.Process(feed, data, now);

            lock (_passagesLock)
            {
                _passages.AddRange(update.Passages);
                _passages.RemoveAll(p => now - p.Time > PassageMemory);
            }

            var followed = _followedRoutes;
            var toStore = update.Samples.Where(s => followed.Contains(s.RouteId)).ToList();
            foreach (var s in toStore) model.Add(s);
            var evaluations = accuracy.Resolve(data, update.Passages, now);
            if (toStore.Count > 0 || evaluations.Count > 0) await StoreSamplesAsync(toStore, evaluations, ct);
        }
        finally
        {
            _fetchLock.Release();
        }
    }

    private async Task StoreSamplesAsync(List<SegmentSample> samples, List<EtaEvaluation> evaluations, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.SegmentObservations.AddRange(samples.Select(s => new SegmentObservation
        {
            FromStopId = s.FromStopId,
            ToStopId = s.ToStopId,
            RouteId = s.RouteId,
            DepartedAt = s.DepartedAt.ToUnixTimeSeconds(),
            DayType = (byte)s.DayType,
            Hour = (byte)s.Hour,
            Seconds = (float)s.Seconds,
        }));
        db.EtaEvaluations.AddRange(evaluations);
        await db.SaveChangesAsync(ct);
        SamplesRecorded += samples.Count;
    }

    private async Task LoadFollowedRoutesAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _followedRoutes = (await db.ProfileLines.Select(l => l.RouteId).Distinct().ToListAsync(ct)).ToHashSet();
        _followedLoadedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>All'avvio: elimina lo storico scaduto e carica in memoria quello recente.</summary>
    private async Task LoadHistoryAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var cutoff = DateTimeOffset.UtcNow.AddDays(-Math.Max(1, _options.HistoryRetentionDays)).ToUnixTimeSeconds();
            var deleted = await db.SegmentObservations.Where(o => o.DepartedAt < cutoff).ExecuteDeleteAsync(ct);
            await db.EtaEvaluations.Where(o => o.PredictedAt < cutoff).ExecuteDeleteAsync(ct);

            var count = 0;
            await foreach (var o in db.SegmentObservations.AsNoTracking().OrderBy(o => o.DepartedAt)
                               .Select(o => new { o.FromStopId, o.ToStopId, o.DayType, o.Hour, o.Seconds })
                               .AsAsyncEnumerable().WithCancellation(ct))
            {
                model.Add(o.FromStopId, o.ToStopId, (Time.DayType)o.DayType, o.Hour, o.Seconds);
                count++;
            }
            logger.LogInformation("Storico caricato: {Count} tempi osservati ({Deleted} scaduti eliminati)", count, deleted);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Caricamento dello storico fallito");
        }
    }

    /// <summary>Pulizia giornaliera dello storico.</summary>
    public async Task PruneHistoryAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var cutoff = DateTimeOffset.UtcNow.AddDays(-Math.Max(1, _options.HistoryRetentionDays)).ToUnixTimeSeconds();
        await db.SegmentObservations.Where(o => o.DepartedAt < cutoff).ExecuteDeleteAsync(ct);
        await db.EtaEvaluations.Where(o => o.PredictedAt < cutoff).ExecuteDeleteAsync(ct);
    }
}
