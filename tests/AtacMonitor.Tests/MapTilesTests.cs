// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Buffers.Binary;
using AtacMonitor.Map;

namespace AtacMonitor.Tests;

public class MapTilesTests
{
    [Fact]
    public void ReadsBoundsAndZoomFromPmtilesHeader()
    {
        var header = new byte[127];
        "PMTiles"u8.CopyTo(header);
        header[7] = 3;
        header[101] = 15; // zoom massimo
        void E7(int offset, double value) => BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(offset), (int)Math.Round(value * 1e7));
        E7(102, 12.23); E7(106, 41.65); E7(110, 12.86); E7(114, 42.10);
        E7(119, 12.545); E7(123, 41.875);
        var path = Path.GetTempFileName();
        File.WriteAllBytes(path, header);

        var info = MapTiles.ReadHeader(path);
        Assert.True(info.Available);
        Assert.Equal(15, info.MaxZoom);
        Assert.Equal(41.65, info.Bounds![0][0], 6);
        Assert.Equal(12.86, info.Bounds[1][1], 6);
        Assert.Equal(12.545, info.Center![1], 6);
        File.Delete(path);
    }

    [Fact]
    public void RejectsOtherFiles()
    {
        var path = Path.GetTempFileName();
        File.WriteAllBytes(path, new byte[200]);
        Assert.Throws<InvalidDataException>(() => MapTiles.ReadHeader(path));
        File.Delete(path);
    }
}
