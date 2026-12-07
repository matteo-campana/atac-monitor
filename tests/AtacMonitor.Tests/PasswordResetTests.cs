// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using AtacMonitor.Api;
using AtacMonitor.Mail;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AtacMonitor.Tests;

public class PasswordResetTests
{
    // Un token di Identity contiene caratteri che nell'indirizzo vanno codificati.
    private const string Token = "CfDJ8N+abc/def==xyz+/=";

    [Fact]
    public void TokenSurvivesTheLink()
    {
        var encoded = PasswordResetEmail.EncodeToken(Token);

        Assert.DoesNotContain('+', encoded);
        Assert.DoesNotContain('/', encoded);
        Assert.DoesNotContain('=', encoded);
        Assert.Equal(Token, PasswordResetEmail.DecodeToken(encoded));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("non base64 !!")]
    public void BadTokensDecodeToNull(string? encoded) => Assert.Null(PasswordResetEmail.DecodeToken(encoded));

    [Fact]
    public void LinkKeepsUserAndTokenAfterTheHash()
    {
        var link = PasswordResetEmail.Link("https://bus.example.it/", "id-utente", Token);

        Assert.StartsWith("https://bus.example.it/reset-password.html#u=id-utente&t=", link);
        Assert.DoesNotContain("?", link); // niente query string: non arriva al server né nei log
    }

    [Fact]
    public void EmailContainsTheLinkAndTheDeadline()
    {
        var expires = new DateTime(2026, 7, 1, 10, 0, 0, DateTimeKind.Utc);
        var link = PasswordResetEmail.Link("https://bus.example.it", "u1", Token);

        var message = PasswordResetEmail.Build("mario@example.com", "https://bus.example.it", link, expires);

        Assert.Equal("mario@example.com", message.To);
        Assert.Equal(PasswordResetEmail.Tag, message.Tag);
        Assert.Contains(link, message.Text);
        Assert.Contains(System.Net.WebUtility.HtmlEncode(link), message.Html);
        Assert.Contains("1 luglio 2026 alle 12:00", message.Text); // ora legale di Roma
        Assert.Contains("ignora questa email", message.Text);
    }

    [Fact]
    public void ThrottleAllowsOneEmailEveryFewMinutesPerAccount()
    {
        var throttle = new PasswordResetThrottle();
        var now = new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

        Assert.True(throttle.TryAcquire("u1", now));
        Assert.False(throttle.TryAcquire("u1", now.AddMinutes(1)));
        Assert.True(throttle.TryAcquire("u2", now.AddMinutes(1))); // gli altri account non c'entrano
        Assert.True(throttle.TryAcquire("u1", now + PasswordResetThrottle.Interval));
    }

    [Theory]
    [InlineData("https://bus.example.it", true, true)]
    [InlineData(null, true, false)] // senza PUBLIC_URL il link non sarebbe affidabile
    [InlineData("https://bus.example.it", false, false)] // senza Mailgun non si può inviare
    public void ResetNeedsMailgunAndPublicUrl(string? publicUrl, bool mailgun, bool enabled)
    {
        var options = new AppOptions
        {
            PublicUrl = publicUrl,
            MailgunApiKey = mailgun ? "key" : null,
            MailgunDomain = mailgun ? "mg.example.it" : null,
        };
        var mail = new MailgunClient(new NoHttp(), Options.Create(options), NullLogger<MailgunClient>.Instance);

        Assert.Equal(enabled, AuthEndpoints.PasswordResetBaseUrl(options, mail) is not null);
    }

    private sealed class NoHttp : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => throw new InvalidOperationException();
    }
}
