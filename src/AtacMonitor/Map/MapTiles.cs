// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Buffers.Binary;
using Microsoft.Extensions.Options;

namespace AtacMonitor.Map;

/// <summary>Informazioni sulla mappa locale, lette dall'intestazione del file PMTiles.</summary>
public sealed record MapInfo(bool Available, string? Url, double[][]? Bounds, int MaxZoom, double[]? Center);

/// <summary>
/// Mappa vettoriale di Roma servita dal container (file PMTiles), così il browser non dipende
/// dai server di OpenStreetMap. Si cerca prima in /data/map (aggiornabile senza ricompilare),
/// poi nella mappa inclusa nell'immagine.
/// </summary>
public sealed class MapTiles(IOptions<AppOptions> options, IWebHostEnvironment env, ILogger<MapTiles> logger)
{
    public const string FileName = "roma.pmtiles";
    public const string Url = "/map/" + FileName;

    private MapInfo? _info;
    private string? _infoPath;
    private DateTime _infoTime;

    public string? FindFile()
    {
        string[] candidates =
        [
            Path.Combine(options.Value.DataDir, "map", FileName),
            Path.Combine(env.ContentRootPath, "map", FileName),
        ];
        return candidates.FirstOrDefault(File.Exists);
    }

    public MapInfo Info()
    {
        var path = FindFile();
        if (path is null) return new MapInfo(false, null, null, 0, null);
        var modified = File.GetLastWriteTimeUtc(path);
        if (_info is not null && _infoPath == path && _infoTime == modified) return _info;

        try
        {
            _info = ReadHeader(path);
            _infoPath = path;
            _infoTime = modified;
            return _info;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "File della mappa {Path} non valido", path);
            return new MapInfo(false, null, null, 0, null);
        }
    }

    /// <summary>Intestazione PMTiles v3 (127 byte): zoom massimo, limiti e centro.</summary>
    internal static MapInfo ReadHeader(string path)
    {
        Span<byte> h = stackalloc byte[127];
        using (var f = File.OpenRead(path)) f.ReadExactly(h);
        if (!h[..7].SequenceEqual("PMTiles"u8) || h[7] != 3)
            throw new InvalidDataException("Non è un file PMTiles v3");

        static double E7(ReadOnlySpan<byte> b) => BinaryPrimitives.ReadInt32LittleEndian(b) / 1e7;
        var maxZoom = h[101];
        double minLon = E7(h[102..]), minLat = E7(h[106..]), maxLon = E7(h[110..]), maxLat = E7(h[114..]);
        double centerLon = E7(h[119..]), centerLat = E7(h[123..]);
        return new MapInfo(true, Url, [[minLat, minLon], [maxLat, maxLon]], maxZoom, [centerLat, centerLon]);
    }
}
