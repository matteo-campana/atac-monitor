// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace AtacMonitor.Mail;

public sealed record EmailMessage(string To, string Subject, string Text, string Html, string Tag);

public sealed record MailingListInfo(string Address, string? Name, int Members);

/// <summary>Errore di invio, con un messaggio in italiano da mostrare all'amministratore.</summary>
public sealed class MailException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Invio delle email con le API HTTP di Mailgun. Si usa solo su richiesta di un amministratore
/// (inviti, email di prova): l'app non contatta Mailgun durante l'uso normale.
/// </summary>
public sealed class MailgunClient(IHttpClientFactory httpFactory, IOptions<AppOptions> options, ILogger<MailgunClient> logger)
{
    public const string HttpClientName = "mailgun";

    public MailgunSettings? Settings => options.Value.Mailgun;

    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        var settings = Settings ?? throw new MailException("Invio email non configurato: imposta MAILGUN_API_KEY e MAILGUN_DOMAIN.");
        var form = new Dictionary<string, string>
        {
            ["from"] = settings.Sender,
            ["to"] = message.To,
            ["subject"] = message.Subject,
            ["text"] = message.Text,
            ["html"] = message.Html,
            ["o:tag"] = message.Tag,
            // Niente tracciamento di aperture e clic: i link restano quelli dell'app, senza passare da Mailgun.
            ["o:tracking"] = "no",
            ["o:tracking-clicks"] = "no",
            ["o:tracking-opens"] = "no",
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{settings.ApiBase}/v3/{Uri.EscapeDataString(settings.Domain)}/messages")
        {
            Content = new FormUrlEncodedContent(form),
        };
        await SendRequestAsync(settings, request, ct);
        logger.LogInformation("Email \"{Tag}\" inviata con Mailgun", message.Tag);
    }

    /// <summary>Mailing list dell'account Mailgun (le prime 100).</summary>
    public async Task<IReadOnlyList<MailingListInfo>> GetMailingListsAsync(CancellationToken ct)
    {
        var settings = Settings ?? throw new MailException("Invio email non configurato: imposta MAILGUN_API_KEY e MAILGUN_DOMAIN.");
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{settings.ApiBase}/v3/lists/pages?limit=100");
        using var response = await SendRequestAsync(settings, request, ct);
        var page = await response.Content.ReadFromJsonAsync<ListsPage>(ct);
        return (page?.Items ?? [])
            .Where(l => !string.IsNullOrWhiteSpace(l.Address))
            .Select(l => new MailingListInfo(l.Address!, string.IsNullOrWhiteSpace(l.Name) ? null : l.Name, l.MembersCount))
            .OrderBy(l => l.Address, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task<HttpResponseMessage> SendRequestAsync(MailgunSettings settings, HttpRequestMessage request, CancellationToken ct)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes("api:" + settings.ApiKey)));
        HttpResponseMessage response;
        try
        {
            response = await httpFactory.CreateClient(HttpClientName).SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Mailgun non raggiungibile");
            throw new MailException("Mailgun non raggiungibile: controlla la connessione del server e riprova.", ex);
        }
        if (response.IsSuccessStatusCode) return response;

        using (response)
        {
            var detail = await ReadErrorAsync(response, ct);
            logger.LogWarning("Mailgun ha risposto {Status}: {Detail}", (int)response.StatusCode, detail);
            throw new MailException(Describe(response.StatusCode, detail, settings));
        }
    }

    /// <summary>Traduce le risposte di errore di Mailgun in indicazioni utili.</summary>
    internal static string Describe(HttpStatusCode status, string? detail, MailgunSettings settings) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
            $"Mailgun ha rifiutato la chiave API. Controlla MAILGUN_API_KEY e che la regione ({settings.Region.ToUpperInvariant()}) sia quella dell'account.",
        HttpStatusCode.NotFound =>
            $"Mailgun non trova il dominio {settings.Domain}. Controlla MAILGUN_DOMAIN e MAILGUN_REGION ({settings.Region.ToUpperInvariant()}).",
        HttpStatusCode.TooManyRequests => "Mailgun ha limitato gli invii: riprova tra qualche minuto.",
        _ => $"Mailgun ha risposto con l'errore {(int)status}{(string.IsNullOrWhiteSpace(detail) ? "." : ": " + detail)}",
    };

    private static async Task<string?> ReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(body)) return null;
            try
            {
                var error = System.Text.Json.JsonSerializer.Deserialize<ErrorBody>(body);
                if (!string.IsNullOrWhiteSpace(error?.Message)) body = error.Message;
            }
            catch (System.Text.Json.JsonException) { }
            body = body.Trim();
            return body.Length > 200 ? body[..200] + "…" : body;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private sealed record ErrorBody([property: JsonPropertyName("message")] string? Message);

    private sealed record ListsPage([property: JsonPropertyName("items")] List<ListItem>? Items);

    private sealed record ListItem(
        [property: JsonPropertyName("address")] string? Address,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("members_count")] int MembersCount);
}
