// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Buffers.Binary;
using System.IO.Compression;

namespace AtacMonitor.Map;

/// <summary>
/// Lettore minimale di file PMTiles v3: elenca le tile di un livello di zoom e ne restituisce i byte
/// (già decompressi). Specifica: https://github.com/protomaps/PMTiles/blob/main/spec/v3/spec.md
/// </summary>
public sealed class PmtilesReader : IDisposable
{
    private readonly FileStream _file;
    private readonly ulong _rootOffset, _rootLength, _leafOffset, _tileDataOffset;
    private readonly byte _internalCompression, _tileCompression;

    public int MaxZoom { get; }

    public PmtilesReader(string path)
    {
        _file = File.OpenRead(path);
        Span<byte> h = stackalloc byte[127];
        _file.ReadExactly(h);
        if (!h[..7].SequenceEqual("PMTiles"u8) || h[7] != 3) throw new InvalidDataException("Non è un file PMTiles v3");
        _rootOffset = BinaryPrimitives.ReadUInt64LittleEndian(h[8..]);
        _rootLength = BinaryPrimitives.ReadUInt64LittleEndian(h[16..]);
        _leafOffset = BinaryPrimitives.ReadUInt64LittleEndian(h[40..]);
        _tileDataOffset = BinaryPrimitives.ReadUInt64LittleEndian(h[56..]);
        _internalCompression = h[97];
        _tileCompression = h[98];
        MaxZoom = h[101];
    }

    /// <summary>Tutte le tile del livello <paramref name="zoom"/>: coordinate e contenuto decompresso.</summary>
    public IEnumerable<(int Z, int X, int Y, byte[] Data)> TilesAtZoom(int zoom)
    {
        var first = FirstIdOfZoom(zoom);
        var last = first + (1UL << zoom) * (1UL << zoom);
        foreach (var (tileId, offset, length) in Entries(_rootOffset, _rootLength, first, last))
        {
            var (z, x, y) = TileIdToZxy(tileId);
            yield return (z, x, y, Decompress(Read(_tileDataOffset + offset, length), _tileCompression));
        }
    }

    private IEnumerable<(ulong TileId, ulong Offset, ulong Length)> Entries(ulong dirOffset, ulong dirLength, ulong first, ulong last)
    {
        var dir = Decompress(Read(dirOffset, dirLength), _internalCompression);
        var pos = 0;
        var n = (int)ReadVarint(dir, ref pos);
        var ids = new ulong[n];
        var runs = new ulong[n];
        var lengths = new ulong[n];
        var offsets = new ulong[n];
        ulong id = 0;
        for (var i = 0; i < n; i++) { id += ReadVarint(dir, ref pos); ids[i] = id; }
        for (var i = 0; i < n; i++) runs[i] = ReadVarint(dir, ref pos);
        for (var i = 0; i < n; i++) lengths[i] = ReadVarint(dir, ref pos);
        for (var i = 0; i < n; i++)
        {
            var v = ReadVarint(dir, ref pos);
            offsets[i] = v == 0 && i > 0 ? offsets[i - 1] + lengths[i - 1] : v - 1;
        }

        for (var i = 0; i < n; i++)
        {
            if (runs[i] == 0)
            {
                // Directory foglia: copre gli id da ids[i] fino all'inizio della voce successiva.
                var end = i + 1 < n ? ids[i + 1] : ulong.MaxValue;
                if (end <= first || ids[i] >= last) continue;
                foreach (var e in Entries(_leafOffset + offsets[i], lengths[i], first, last)) yield return e;
            }
            else
            {
                for (ulong r = 0; r < runs[i]; r++)
                {
                    var tid = ids[i] + r;
                    if (tid >= first && tid < last) yield return (tid, offsets[i], lengths[i]);
                }
            }
        }
    }

    private byte[] Read(ulong offset, ulong length)
    {
        var buffer = new byte[length];
        _file.Seek((long)offset, SeekOrigin.Begin);
        _file.ReadExactly(buffer);
        return buffer;
    }

    private static byte[] Decompress(byte[] data, byte compression)
    {
        if (compression is 0 or 1) return data; // sconosciuta o nessuna
        if (compression != 2) throw new NotSupportedException($"Compressione PMTiles {compression} non supportata");
        using var gz = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        using var output = new MemoryStream(data.Length * 4);
        gz.CopyTo(output);
        return output.ToArray();
    }

    private static ulong ReadVarint(byte[] buffer, ref int pos)
    {
        ulong result = 0;
        var shift = 0;
        while (true)
        {
            var b = buffer[pos++];
            result |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) return result;
            shift += 7;
        }
    }

    public static ulong FirstIdOfZoom(int zoom)
    {
        ulong acc = 0;
        for (var z = 0; z < zoom; z++) acc += (1UL << z) * (1UL << z);
        return acc;
    }

    /// <summary>Da id di tile (curva di Hilbert per livello) a coordinate z/x/y.</summary>
    public static (int Z, int X, int Y) TileIdToZxy(ulong tileId)
    {
        ulong acc = 0;
        for (var z = 0; z < 32; z++)
        {
            var count = (1UL << z) * (1UL << z);
            if (acc + count > tileId) return (z, IdOnLevel(z, tileId - acc).X, IdOnLevel(z, tileId - acc).Y);
            acc += count;
        }
        throw new ArgumentOutOfRangeException(nameof(tileId));
    }

    private static (int X, int Y) IdOnLevel(int z, ulong pos)
    {
        var n = 1L << z;
        long tx = 0, ty = 0;
        var t = pos;
        for (long s = 1; s < n; s *= 2)
        {
            var rx = (long)(1 & (t / 2));
            var ry = (long)(1 & (t ^ (ulong)rx));
            if (ry == 0)
            {
                if (rx == 1) { tx = s - 1 - tx; ty = s - 1 - ty; }
                (tx, ty) = (ty, tx);
            }
            tx += s * rx;
            ty += s * ry;
            t /= 4;
        }
        return ((int)tx, (int)ty);
    }

    public void Dispose() => _file.Dispose();
}
