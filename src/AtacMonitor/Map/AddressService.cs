// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

namespace AtacMonitor.Map;

/// <summary>Costruisce l'indice degli indirizzi dalla mappa locale all'avvio e quando il file della mappa cambia.</summary>
public sealed class AddressService(MapTiles map, ILogger<AddressService> logger) : BackgroundService
{
    private volatile AddressIndex? _index;
    private string? _builtFrom;
    private DateTime _builtTime;

    public AddressIndex? Index => _index;

    /// <summary>False se manca la mappa locale: la ricerca indirizzi non è disponibile.</summary>
    public bool Available => map.FindFile() is not null;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Yield();
        while (!ct.IsCancellationRequested)
        {
            var path = map.FindFile();
            if (path is not null && (path != _builtFrom || File.GetLastWriteTimeUtc(path) != _builtTime))
            {
                try
                {
                    var started = DateTime.UtcNow;
                    var modified = File.GetLastWriteTimeUtc(path);
                    var index = await Task.Run(() => AddressIndex.Build(path), ct);
                    _index = index;
                    _builtFrom = path;
                    _builtTime = modified;
                    logger.LogInformation(
                        "Indice indirizzi pronto in {Seconds:F1}s: {Streets} vie, {Numbers} numeri civici, {Pois} luoghi",
                        (DateTime.UtcNow - started).TotalSeconds, index.StreetCount, index.HouseNumberCount, index.PoiCount);
                    GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    logger.LogError(ex, "Costruzione dell'indice indirizzi fallita");
                }
            }
            try { await Task.Delay(TimeSpan.FromMinutes(10), ct); }
            catch (OperationCanceledException) { break; }
        }
    }
}
