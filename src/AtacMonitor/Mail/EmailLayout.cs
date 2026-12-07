// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.Net;
using AtacMonitor.Time;

namespace AtacMonitor.Mail;

/// <summary>Impaginazione comune delle email (HTML con stili in linea, come vogliono i client di posta).</summary>
internal static class EmailLayout
{
    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");

    public static string H(string value) => WebUtility.HtmlEncode(value);

    /// <summary>Data e ora di Roma in forma leggibile: "14 dicembre 2026 alle 12:30".</summary>
    public static string RomeTime(DateTime utc) =>
        RomeClock.ToLocal(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)))
            .ToString("d MMMM yyyy 'alle' HH:mm", Italian);

    /// <summary>Email con un pulsante: testi già pronti (non HTML), il layout li codifica.</summary>
    public static string Html(string subject, string intro, string buttonText, string link, string details, string fallbackHtml, string footer) => $$"""
        <!DOCTYPE html>
        <html lang="it">
        <head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>{{H(subject)}}</title></head>
        <body style="margin:0;padding:0;background:#f3f4f6;font-family:system-ui,-apple-system,'Segoe UI',Roboto,sans-serif;color:#111827;">
          <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:#f3f4f6;padding:24px 12px;">
            <tr><td align="center">
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:480px;background:#ffffff;border-radius:16px;padding:28px 24px;">
                <tr><td style="font-size:32px;line-height:1;">🚌</td></tr>
                <tr><td style="padding-top:8px;font-size:22px;font-weight:700;">Bus Roma</td></tr>
                <tr><td style="padding-top:16px;font-size:16px;line-height:1.5;">Ciao,<br>{{H(intro)}}</td></tr>
                <tr><td align="center" style="padding:24px 0;">
                  <a href="{{H(link)}}" style="display:inline-block;background:#b3122e;color:#ffffff;text-decoration:none;font-weight:600;font-size:16px;padding:12px 24px;border-radius:10px;">{{H(buttonText)}}</a>
                </td></tr>
                <tr><td style="font-size:14px;line-height:1.5;color:#4b5563;">{{H(details)}}</td></tr>
                <tr><td style="padding-top:16px;font-size:13px;line-height:1.5;color:#4b5563;">{{fallbackHtml}}</td></tr>
                <tr><td style="padding-top:20px;font-size:12px;color:#9ca3af;">{{H(footer)}}</td></tr>
              </table>
            </td></tr>
          </table>
        </body>
        </html>
        """;
}
