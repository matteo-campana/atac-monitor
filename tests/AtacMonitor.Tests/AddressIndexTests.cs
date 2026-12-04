// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using AtacMonitor.Map;

namespace AtacMonitor.Tests;

public class AddressIndexTests
{
    [Theory]
    [InlineData("P.za Venezia", "piazza venezia")]
    [InlineData("v.le Trastevere, 50", "viale trastevere 50")]
    [InlineData("C.so Vittorio Emanuele II", "corso vittorio emanuele ii")]
    [InlineData("Lgt. Sanzio", "lungotevere sanzio")]
    [InlineData("Via dell'Amba Aradam", "via dell amba aradam")]
    [InlineData("Piazza Sant’Egidio", "piazza sant egidio")]
    [InlineData("Via Unità Nazionale", "via unita nazionale")]
    public void NormalizesAbbreviationsAccentsAndPunctuation(string input, string expected) =>
        Assert.Equal(expected, AddressIndex.Normalize(input));

    [Theory]
    [InlineData("via appia nuova 123", "via appia nuova", "123")]
    [InlineData("via appia nuova 12 b", "via appia nuova", "12b")]
    [InlineData("via del corso 12a", "via del corso", "12a")]
    [InlineData("via 4 novembre", "via 4 novembre", null)]
    [InlineData("via xx settembre 8", "via xx settembre", "8")]
    [InlineData("termini", "termini", null)]
    public void SplitsHouseNumber(string query, string street, string? number)
    {
        var (s, n) = AddressIndex.SplitHouseNumber(query);
        Assert.Equal(street, s);
        Assert.Equal(number, n);
    }

    [Theory]
    [InlineData("4", "#4")]
    [InlineData("quattro", "#4")]
    [InlineData("xx", "#20")]
    [InlineData("venti", "#20")]
    [InlineData("ii", "#2")]
    [InlineData("secondo", "#2")]
    [InlineData("iv", "#4")]
    [InlineData("via", null)]
    [InlineData("v", null)] // una lettera sola resta una parola (es. "v" = via)
    public void CanonicalizesNumbers(string token, string? expected) =>
        Assert.Equal(expected, AddressIndex.Canon(token));
}

public class PmtilesReaderTests
{
    [Theory]
    [InlineData(0UL, 0, 0, 0)]
    [InlineData(1UL, 1, 0, 0)]
    [InlineData(2UL, 1, 0, 1)]
    [InlineData(3UL, 1, 1, 1)]
    [InlineData(4UL, 1, 1, 0)]
    [InlineData(5UL, 2, 0, 0)]
    public void ConvertsTileIdsAlongTheHilbertCurve(ulong id, int z, int x, int y) =>
        Assert.Equal((z, x, y), PmtilesReader.TileIdToZxy(id));

    [Fact]
    public void FirstIdOfZoomCountsAllLowerLevels()
    {
        Assert.Equal(0UL, PmtilesReader.FirstIdOfZoom(0));
        Assert.Equal(1UL, PmtilesReader.FirstIdOfZoom(1));
        Assert.Equal(5UL, PmtilesReader.FirstIdOfZoom(2));
        Assert.Equal(21UL, PmtilesReader.FirstIdOfZoom(3));
    }
}
