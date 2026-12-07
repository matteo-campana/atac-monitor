// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

namespace AtacMonitor.Tests;

public class UmamiSettingsTests
{
    private const string Id = "4f2b9c1e-8d3a-4b7e-9f10-2a6c5e8d7b31";

    [Fact]
    public void ValidValuesEnableAnalytics()
    {
        var umami = UmamiSettings.From(" https://stats.example.it/script.js ", Id.ToUpperInvariant());

        Assert.NotNull(umami);
        Assert.Equal("https://stats.example.it/script.js", umami.ScriptUrl);
        Assert.Equal(Id, umami.WebsiteId);
        Assert.Equal("https://stats.example.it", umami.Origin);
    }

    [Fact]
    public void OriginKeepsNonDefaultPort()
    {
        var umami = UmamiSettings.From("http://192.168.1.10:3000/script.js", Id);

        Assert.Equal("http://192.168.1.10:3000", umami?.Origin);
    }

    [Theory]
    [InlineData(null, Id)]
    [InlineData("", Id)]
    [InlineData("https://stats.example.it/script.js", null)]
    [InlineData("https://stats.example.it/script.js", " ")]
    [InlineData("stats.example.it/script.js", Id)]
    [InlineData("javascript:alert(1)", Id)]
    [InlineData("ftp://stats.example.it/script.js", Id)]
    [InlineData("https://stats.example.it/script.js", "non-un-id")]
    [InlineData("https://stats.example.it/script.js", "1234'; script-src *")]
    public void MissingOrInvalidValuesDisableAnalytics(string? scriptUrl, string? websiteId)
    {
        Assert.Null(UmamiSettings.From(scriptUrl, websiteId));
    }

    [Fact]
    public void OptionsExposeUmamiOnlyWhenConfigured()
    {
        Assert.Null(new AppOptions().Umami);
        Assert.NotNull(new AppOptions { UmamiScriptUrl = "https://stats.example.it/script.js", UmamiWebsiteId = Id }.Umami);
    }
}
