// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.Net;
using AtacMonitor.Time;

namespace AtacMonitor.Mail;

/// <summary>Email d'invito (stesso messaggio per tutti), in versione testo e HTML.</summary>
public static class InviteEmail
{
    public const string Tag = "invito";

    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");

    /// <summary>Link di registrazione: la pagina di accesso con il codice già inserito.</summary>
    public static string Link(string baseUrl, string code) =>
        $"{baseUrl.TrimEnd('/')}/login.html?invito={Uri.EscapeDataString(code)}";

    /// <param name="to">Destinatario: la persona invitata o l'indirizzo della mailing list.</param>
    /// <param name="personal">true se l'invito vale solo per l'indirizzo del destinatario.</param>
    public static EmailMessage Build(string to, string baseUrl, string code, DateTime expiresAtUtc, bool personal)
    {
        var link = Link(baseUrl, code);
        var loginPage = $"{baseUrl.TrimEnd('/')}/login.html";
        var expires = RomeClock.ToLocal(new DateTimeOffset(DateTime.SpecifyKind(expiresAtUtc, DateTimeKind.Utc)))
            .ToString("d MMMM yyyy 'alle' HH:mm", Italian);
        var validity = personal
            ? $"Il link è personale: registrati con questo indirizzo email ({to}). Vale una sola volta, fino al {expires}."
            : $"Il link vale fino al {expires} e per un numero limitato di persone: non aspettare troppo.";
        const string Subject = "Il tuo invito a Bus Roma";
        const string Intro = "hai ricevuto un invito per usare Bus Roma, l'app che mostra dove sono i bus e i tram di Roma e quando arrivano alla tua fermata.";
        const string Ignore = "Se non ti aspettavi questa email puoi ignorarla.";

        var text = $"""
            Ciao,
            {Intro}

            Per creare il tuo account apri questo link:
            {link}

            {validity}

            Se il link non funziona, apri {loginPage}, scegli "Ho un invito" e inserisci il codice {code}.

            {Ignore}
            """;

        static string H(string value) => WebUtility.HtmlEncode(value);
        var html = $$"""
            <!DOCTYPE html>
            <html lang="it">
            <head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>{{H(Subject)}}</title></head>
            <body style="margin:0;padding:0;background:#f3f4f6;font-family:system-ui,-apple-system,'Segoe UI',Roboto,sans-serif;color:#111827;">
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:#f3f4f6;padding:24px 12px;">
                <tr><td align="center">
                  <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:480px;background:#ffffff;border-radius:16px;padding:28px 24px;">
                    <tr><td style="font-size:32px;line-height:1;">🚌</td></tr>
                    <tr><td style="padding-top:8px;font-size:22px;font-weight:700;">Bus Roma</td></tr>
                    <tr><td style="padding-top:16px;font-size:16px;line-height:1.5;">Ciao,<br>{{H(Intro)}}</td></tr>
                    <tr><td align="center" style="padding:24px 0;">
                      <a href="{{H(link)}}" style="display:inline-block;background:#b3122e;color:#ffffff;text-decoration:none;font-weight:600;font-size:16px;padding:12px 24px;border-radius:10px;">Crea il tuo account</a>
                    </td></tr>
                    <tr><td style="font-size:14px;line-height:1.5;color:#4b5563;">{{H(validity)}}</td></tr>
                    <tr><td style="padding-top:16px;font-size:13px;line-height:1.5;color:#4b5563;">
                      Se il pulsante non funziona, apri <a href="{{H(loginPage)}}" style="color:#b3122e;">{{H(loginPage)}}</a>,
                      scegli "Ho un invito" e inserisci il codice
                      <span style="font-family:ui-monospace,monospace;font-weight:700;letter-spacing:.05em;">{{H(code)}}</span>.
                    </td></tr>
                    <tr><td style="padding-top:20px;font-size:12px;color:#9ca3af;">{{H(Ignore)}}</td></tr>
                  </table>
                </td></tr>
              </table>
            </body>
            </html>
            """;
        return new EmailMessage(to, Subject, text, html, Tag);
    }

    /// <summary>Email di prova per controllare la configurazione dal pannello.</summary>
    public static EmailMessage Test(string to, string baseUrl)
    {
        const string Subject = "Prova di invio da Bus Roma";
        var text = $"""
            Ciao,
            questa è un'email di prova inviata dal pannello di amministrazione di Bus Roma ({baseUrl}).
            Se la leggi, l'invio con Mailgun funziona e puoi mandare gli inviti per email.
            """;
        var html = $"""
            <!DOCTYPE html>
            <html lang="it"><head><meta charset="utf-8"><title>{Subject}</title></head>
            <body style="font-family:system-ui,-apple-system,'Segoe UI',Roboto,sans-serif;color:#111827;line-height:1.5;">
            <p>Ciao,<br>questa è un'email di prova inviata dal pannello di amministrazione di Bus Roma
            (<a href="{WebUtility.HtmlEncode(baseUrl)}">{WebUtility.HtmlEncode(baseUrl)}</a>).</p>
            <p>Se la leggi, l'invio con Mailgun funziona e puoi mandare gli inviti per email.</p>
            </body></html>
            """;
        return new EmailMessage(to, Subject, text, html, "prova");
    }
}
