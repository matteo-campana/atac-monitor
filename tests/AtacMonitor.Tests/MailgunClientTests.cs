// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Net;
using System.Text;
using AtacMonitor.Mail;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AtacMonitor.Tests;

public class MailgunClientTests
{
    private sealed class FakeHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string? RequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            RequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class FakeFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private static MailgunClient NewClient(FakeHandler handler, string? region = "eu") => new(
        new FakeFactory(handler),
        Options.Create(new AppOptions { MailgunApiKey = "key-segreta", MailgunDomain = "mg.example.it", MailgunRegion = region }),
        NullLogger<MailgunClient>.Instance);

    private static readonly EmailMessage Message = new("mario@example.com", "Oggetto", "Testo", "<p>Testo</p>", "invito");

    [Fact]
    public async Task SendsToTheRegionApiWithBasicAuthAndNoTracking()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, """{"id":"<1@mg.example.it>","message":"Queued. Thank you."}""");

        await NewClient(handler).SendAsync(Message, CancellationToken.None);

        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.Equal("https://api.eu.mailgun.net/v3/mg.example.it/messages", handler.Request.RequestUri!.ToString());
        Assert.Equal("Basic", handler.Request.Headers.Authorization!.Scheme);
        Assert.Equal("api:key-segreta", Encoding.UTF8.GetString(Convert.FromBase64String(handler.Request.Headers.Authorization.Parameter!)));
        var form = handler.RequestBody!.Split('&').Select(p => p.Split('=')).ToDictionary(p => WebUtility.UrlDecode(p[0]), p => WebUtility.UrlDecode(p[1]));
        Assert.Equal("mario@example.com", form["to"]);
        Assert.Equal("Bus Roma <noreply@mg.example.it>", form["from"]);
        Assert.Equal("invito", form["o:tag"]);
        Assert.Equal("no", form["o:tracking"]);
    }

    [Fact]
    public async Task WrongKeyGivesAHelpfulMessage()
    {
        var handler = new FakeHandler(HttpStatusCode.Unauthorized, "Forbidden");

        var error = await Assert.ThrowsAsync<MailException>(() => NewClient(handler).SendAsync(Message, CancellationToken.None));

        Assert.Contains("MAILGUN_API_KEY", error.Message);
        Assert.DoesNotContain("key-segreta", error.Message);
    }

    [Fact]
    public async Task OtherErrorsShowMailgunsMessage()
    {
        var handler = new FakeHandler(HttpStatusCode.BadRequest, """{"message":"'to' parameter is not a valid address."}""");

        var error = await Assert.ThrowsAsync<MailException>(() => NewClient(handler).SendAsync(Message, CancellationToken.None));

        Assert.Contains("'to' parameter is not a valid address.", error.Message);
    }

    [Fact]
    public async Task ReadsMailingLists()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, """
            {"items":[
              {"address":"zeta@mg.example.it","name":"","members_count":3},
              {"address":"amici@mg.example.it","name":"Amici","members_count":12}
            ],"paging":{}}
            """);

        var lists = await NewClient(handler, region: null).GetMailingListsAsync(CancellationToken.None);

        Assert.Equal("https://api.mailgun.net/v3/lists/pages?limit=100", handler.Request!.RequestUri!.ToString());
        Assert.Equal([new MailingListInfo("amici@mg.example.it", "Amici", 12), new MailingListInfo("zeta@mg.example.it", null, 3)], lists);
    }
}
