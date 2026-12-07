// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace AtacMonitor.Mail;

/// <summary>Email con il link per scegliere una nuova password.</summary>
public static class PasswordResetEmail
{
    public const string Tag = "reset-password";

    /// <summary>Validità del link (è anche la durata dei token di Identity, vedi Program.cs).</summary>
    public static readonly TimeSpan Lifespan = TimeSpan.FromHours(1);

    /// <summary>
    /// Link alla pagina di reset. Utente e token stanno dopo "#": il browser non li manda al server
    /// né ad altri siti, quindi non finiscono nei log del proxy né nelle statistiche.
    /// </summary>
    public static string Link(string baseUrl, string userId, string token) =>
        $"{baseUrl.TrimEnd('/')}/reset-password.html#u={Uri.EscapeDataString(userId)}&t={EncodeToken(token)}";

    /// <summary>Il token di Identity contiene + / =: lo si codifica in Base64 URL-safe.</summary>
    public static string EncodeToken(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    public static string? DecodeToken(string? encoded)
    {
        if (string.IsNullOrWhiteSpace(encoded) || encoded.Length > 2000) return null;
        try { return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(encoded)); }
        catch (FormatException) { return null; }
    }

    public static EmailMessage Build(string to, string baseUrl, string link, DateTime expiresAtUtc)
    {
        const string Subject = "Reimposta la password di Bus Roma";
        const string Intro = "hai chiesto di reimpostare la password del tuo account Bus Roma.";
        const string Footer = "Se non hai chiesto tu il cambio, ignora questa email: la tua password resta quella di prima.";
        var expires = EmailLayout.RomeTime(expiresAtUtc);
        var details = $"Il link vale fino al {expires} e una sola volta. Dopo il cambio, le sessioni aperte sugli altri dispositivi si chiudono.";
        var loginPage = $"{baseUrl.TrimEnd('/')}/login.html";

        var text = $"""
            Ciao,
            {Intro}

            Per scegliere una nuova password apri questo link:
            {link}

            {details}

            Se è scaduto, chiedine un altro da {loginPage} → "Password dimenticata?".

            {Footer}
            """;
        var fallback = $"""
            Se il pulsante non funziona, copia questo indirizzo nel browser:<br>
            <span style="word-break:break-all;">{EmailLayout.H(link)}</span>
            """;
        var html = EmailLayout.Html(Subject, Intro, "Scegli una nuova password", link, details, fallback, Footer);
        return new EmailMessage(to, Subject, text, html, Tag);
    }
}
