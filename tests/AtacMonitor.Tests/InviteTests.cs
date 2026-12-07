// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using AtacMonitor.Api;
using AtacMonitor.Data;
using AtacMonitor.Mail;

namespace AtacMonitor.Tests;

public class InviteRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    private static Invite NewInvite(int maxUses = 1, int useCount = 0, string? email = null, int days = 7, bool revoked = false) => new()
    {
        Code = "ABCDE-FGHJK",
        CreatedById = "admin",
        CreatedAt = Now.AddDays(-1),
        ExpiresAt = Now.AddDays(days),
        MaxUses = maxUses,
        UseCount = useCount,
        Email = email,
        RevokedAt = revoked ? Now.AddHours(-1) : null,
    };

    [Fact]
    public void ValidInviteCanBeUsed() => Assert.Null(InviteRules.CheckRedeem(NewInvite(), "mario@example.com", Now));

    [Fact]
    public void UnknownCodeIsRejected() => Assert.NotNull(InviteRules.CheckRedeem(null, "mario@example.com", Now));

    [Fact]
    public void ExpiredInviteIsRejected() =>
        Assert.Contains("scaduto", InviteRules.CheckRedeem(NewInvite(days: -1), "mario@example.com", Now));

    [Fact]
    public void RevokedInviteIsRejected() =>
        Assert.Contains("disattivato", InviteRules.CheckRedeem(NewInvite(maxUses: 5, useCount: 2, revoked: true), "a@b.it", Now));

    [Fact]
    public void PersonalInviteWorksOnce() =>
        Assert.Contains("già stato usato", InviteRules.CheckRedeem(NewInvite(useCount: 1), "mario@example.com", Now));

    [Fact]
    public void MultiUseLinkWorksUntilTheLimit()
    {
        Assert.Null(InviteRules.CheckRedeem(NewInvite(maxUses: 3, useCount: 2), "c@example.com", Now));
        Assert.Contains("numero massimo", InviteRules.CheckRedeem(NewInvite(maxUses: 3, useCount: 3), "d@example.com", Now));
    }

    [Fact]
    public void EmailInviteOnlyWorksForThatAddress()
    {
        var invite = NewInvite(email: "Mario@Example.com");
        Assert.Null(InviteRules.CheckRedeem(invite, " mario@example.COM ", Now));
        Assert.Contains("riservato", InviteRules.CheckRedeem(invite, "luigi@example.com", Now));
        // Senza email (pagina di registrazione appena aperta) controlla solo la validità.
        Assert.Null(InviteRules.CheckRedeem(invite, null, Now));
    }

    [Fact]
    public void StatusPrefersRevokedThenFullThenExpired()
    {
        Assert.Equal(InviteStatus.Attivo, InviteRules.Status(NewInvite(), Now));
        Assert.Equal(InviteStatus.Disattivato, InviteRules.Status(NewInvite(useCount: 1, revoked: true), Now));
        Assert.Equal(InviteStatus.Esaurito, InviteRules.Status(NewInvite(useCount: 1, days: -1), Now));
        Assert.Equal(InviteStatus.Scaduto, InviteRules.Status(NewInvite(days: -1), Now));
    }

    [Fact]
    public void ValidateCleansTheRequest()
    {
        var error = InviteRules.Validate(14, 20, "  ", " Amici@MG.Example.it ", "  gruppo calcetto  ", mailEnabled: true, out var draft);

        Assert.Null(error);
        Assert.Equal(new InviteDraft(14, 20, null, "amici@mg.example.it", "gruppo calcetto"), draft);
    }

    [Fact]
    public void ValidateUsesDefaults()
    {
        Assert.Null(InviteRules.Validate(null, null, null, null, null, mailEnabled: false, out var draft));
        Assert.Equal(new InviteDraft(7, 1, null, null, null), draft);
    }

    [Theory]
    [InlineData(0, 1, null, null)] // durata
    [InlineData(91, 1, null, null)]
    [InlineData(7, 0, null, null)] // persone
    [InlineData(7, 501, null, null)]
    [InlineData(7, 2, "mario@example.com", null)] // un'email personale vale per una persona
    [InlineData(7, 1, "mario@example.com", "amici@example.com")] // non entrambe
    [InlineData(7, 1, "non-una-email", null)]
    [InlineData(7, 1, "Mario <mario@example.com>", null)]
    [InlineData(7, 1, "mario@example.com\r\nBcc: x@example.com", null)]
    [InlineData(7, 5, null, "lista-senza-dominio")]
    public void ValidateRejectsBadRequests(int days, int maxUses, string? email, string? list) =>
        Assert.NotNull(InviteRules.Validate(days, maxUses, email, list, null, mailEnabled: true, out _));

    [Fact]
    public void EmailNeedsMailgun() =>
        Assert.Contains("MAILGUN", InviteRules.Validate(7, 1, "mario@example.com", null, null, mailEnabled: false, out _));
}

public class MailgunSettingsTests
{
    [Fact]
    public void DefaultsToUsRegionAndNoReplySender()
    {
        var settings = MailgunSettings.From(" key-123 ", " MG.Example.IT ", null, null);

        Assert.NotNull(settings);
        Assert.Equal("key-123", settings.ApiKey);
        Assert.Equal("mg.example.it", settings.Domain);
        Assert.Equal("https://api.mailgun.net", settings.ApiBase);
        Assert.Equal("Bus Roma <noreply@mg.example.it>", settings.Sender);
    }

    [Fact]
    public void EuRegionUsesEuApi() =>
        Assert.Equal("https://api.eu.mailgun.net", MailgunSettings.From("key", "mg.example.it", "EU", null)?.ApiBase);

    [Fact]
    public void CustomSenderIsKept() =>
        Assert.Equal("\"Bus Roma\" <inviti@example.it>", MailgunSettings.From("key", "mg.example.it", "eu", "Bus Roma <inviti@example.it>")?.Sender);

    [Theory]
    [InlineData(null, "mg.example.it", null, null)]
    [InlineData("key", null, null, null)]
    [InlineData("key", "non un dominio", null, null)]
    [InlineData("key", "https://mg.example.it", null, null)]
    [InlineData("key", "mg.example.it", "asia", null)]
    [InlineData("key", "mg.example.it", null, "non-un-mittente")]
    [InlineData("key", "mg.example.it", null, "x@example.it\r\nBcc: y@example.it")]
    public void InvalidValuesDisableMail(string? key, string? domain, string? region, string? from) =>
        Assert.Null(MailgunSettings.From(key, domain, region, from));

    [Fact]
    public void ToStringHidesTheApiKey() =>
        Assert.DoesNotContain("segretissima", MailgunSettings.From("segretissima", "mg.example.it", null, null)!.ToString());

    [Fact]
    public void PublicUrlIsNormalized()
    {
        Assert.Equal("https://atacmonitor.example.com", new AppOptions { PublicUrl = " https://atacmonitor.example.com/ " }.PublicBaseUrl);
        Assert.Equal("https://example.com/bus", new AppOptions { PublicUrl = "https://example.com/bus/" }.PublicBaseUrl);
        Assert.Null(new AppOptions { PublicUrl = "atacmonitor.example.com" }.PublicBaseUrl);
        Assert.Null(new AppOptions { PublicUrl = "javascript:alert(1)" }.PublicBaseUrl);
    }
}

public class InviteEmailTests
{
    private static readonly DateTime Expires = new(2026, 12, 14, 11, 30, 0, DateTimeKind.Utc);

    [Fact]
    public void LinkOpensRegistrationWithTheCode() =>
        Assert.Equal("https://bus.example.it/login.html?invito=ABCDE-FGHJK", InviteEmail.Link("https://bus.example.it/", "ABCDE-FGHJK"));

    [Fact]
    public void PersonalEmailNamesTheAddressAndTheLink()
    {
        var message = InviteEmail.Build("mario@example.com", "https://bus.example.it", "ABCDE-FGHJK", Expires, personal: true);

        Assert.Equal("mario@example.com", message.To);
        Assert.Equal(InviteEmail.Tag, message.Tag);
        Assert.Contains("https://bus.example.it/login.html?invito=ABCDE-FGHJK", message.Text);
        Assert.Contains("https://bus.example.it/login.html?invito=ABCDE-FGHJK", message.Html);
        Assert.Contains("mario@example.com", message.Text);
        Assert.Contains("una sola volta", message.Text);
        // Scadenza in ora di Roma (UTC+1 a dicembre).
        Assert.Contains("14 dicembre 2026 alle 12:30", message.Text);
    }

    [Fact]
    public void MailingListEmailDoesNotTieTheLinkToTheListAddress()
    {
        var message = InviteEmail.Build("amici@mg.example.it", "https://bus.example.it", "ABCDE-FGHJK", Expires, personal: false);

        Assert.DoesNotContain("amici@mg.example.it", message.Text);
        Assert.Contains("numero limitato di persone", message.Text);
    }

    [Fact]
    public void HtmlIsEscaped()
    {
        var message = InviteEmail.Build("x@example.it", "https://bus.example.it/?a=<b>", "ABCDE-FGHJK", Expires, personal: false);

        Assert.DoesNotContain("<b>", message.Html);
    }
}
