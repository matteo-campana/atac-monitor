// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Net.Http.Headers;
using AtacMonitor.Time;
using Microsoft.Extensions.Options;

namespace AtacMonitor.Gtfs;

/// <summary>
/// All'avvio carica il modello salvato (o lo importa se manca); poi ogni notte controlla
/// se Roma Mobilità ha pubblicato un nuovo GTFS statico e, se sì, lo reimporta.
/// </summary>
public sealed class GtfsUpdateService(
    GtfsStore store,
    GtfsImporter importer,
    IHttpClientFactory httpFactory,
    IOptions<AppOptions> options,
    ILogger<GtfsUpdateService> logger) : BackgroundService
{
    private readonly AppOptions _options = options.Value;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private string ModelPath => Path.Combine(_options.GtfsDir, "model.bin");
    private string VersionPath => Path.Combine(_options.GtfsDir, "version.txt");

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        Directory.CreateDirectory(_options.GtfsDir);
        await Task.Yield();

        if (File.Exists(ModelPath))
        {
            try
            {
                store.Status = "Caricamento del modello salvato";
                var data = await Task.Run(() => GtfsSerializer.Load(ModelPath), ct);
                store.Replace(data);
                store.Status = $"Dati del {RomeClock.ToLocal(data.ImportedAt):dd/MM/yyyy HH:mm}";
                logger.LogInformation("Modello GTFS caricato da disco ({Routes} linee)", data.Routes.Length);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Modello GTFS salvato illeggibile, verrà reimportato");
            }
        }

        if (!store.IsReady)
            await UpdateWithRetryAsync(force: true, ct);

        while (!ct.IsCancellationRequested)
        {
            var delay = DelayUntilNextUpdate();
            logger.LogDebug("Prossimo controllo del GTFS statico tra {Delay}", delay);
            try { await Task.Delay(delay, ct); }
            catch (OperationCanceledException) { break; }
            await UpdateWithRetryAsync(force: false, ct);
        }
    }

    private TimeSpan DelayUntilNextUpdate()
    {
        var now = RomeClock.ToLocal(DateTimeOffset.UtcNow);
        var next = now.Date.AddHours(Math.Clamp(_options.GtfsUpdateHour, 0, 23));
        if (next <= now) next = next.AddDays(1);
        return next - now;
    }

    private async Task UpdateWithRetryAsync(bool force, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= 5 && !ct.IsCancellationRequested; attempt++)
        {
            try
            {
                await UpdateAsync(force, ct);
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Aggiornamento del GTFS statico fallito (tentativo {Attempt})", attempt);
                store.Status = store.IsReady ? store.Status : "Errore nel download dei dati, nuovo tentativo a breve";
                try { await Task.Delay(TimeSpan.FromMinutes(attempt * 2), ct); }
                catch (OperationCanceledException) { return; }
            }
        }
    }

    /// <summary>Scarica e importa il GTFS se è cambiato (o sempre, se <paramref name="force"/>).</summary>
    public async Task<bool> UpdateAsync(bool force, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var http = httpFactory.CreateClient("gtfs");
            var known = File.Exists(VersionPath) ? await File.ReadAllTextAsync(VersionPath, ct) : null;

            using var head = new HttpRequestMessage(HttpMethod.Head, _options.StaticGtfsUrl);
            using var headResponse = await http.SendAsync(head, ct);
            var remoteVersion = VersionOf(headResponse.Content.Headers);
            if (!force && store.IsReady && remoteVersion is not null && remoteVersion == known)
            {
                logger.LogInformation("GTFS statico invariato ({Version})", remoteVersion);
                return false;
            }

            store.Status = store.IsReady ? store.Status : "Download dei dati ATAC";
            var zipPath = Path.Combine(_options.GtfsDir, "static.zip");
            var tmp = zipPath + ".download";
            using (var response = await http.GetAsync(_options.StaticGtfsUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                response.EnsureSuccessStatusCode();
                remoteVersion = VersionOf(response.Content.Headers) ?? DateTimeOffset.UtcNow.ToString("O");
                await using var file = File.Create(tmp);
                await response.Content.CopyToAsync(file, ct);
            }
            File.Move(tmp, zipPath, overwrite: true);

            store.Status = store.IsReady ? store.Status : "Elaborazione degli orari (circa un minuto)";
            var data = await Task.Run(() => importer.Import(zipPath, remoteVersion, ct), ct);
            GtfsSerializer.Save(data, ModelPath);
            await File.WriteAllTextAsync(VersionPath, remoteVersion, ct);
            File.Delete(zipPath); // il modello compatto basta: non serve tenere 50 MB di zip

            store.Replace(data);
            store.Status = $"Dati del {RomeClock.ToLocal(data.ImportedAt):dd/MM/yyyy HH:mm}";
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true); // libera la memoria usata dall'import
            return true;
        }
        finally
        {
            _lock.Release();
        }
    }

    private static string? VersionOf(HttpContentHeaders headers) =>
        headers.LastModified?.ToString("O") ?? headers.ContentLength?.ToString();
}
