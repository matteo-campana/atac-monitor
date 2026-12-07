// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using AtacMonitor.Data;
using AtacMonitor.Mail;

namespace AtacMonitor.Api;

public enum InviteStatus
{
    Attivo,
    Esaurito,
    Scaduto,
    Disattivato,
}

/// <summary>Richiesta di creazione di un invito già ripulita e validata.</summary>
public sealed record InviteDraft(int Days, int MaxUses, string? Email, string? MailingList, string? Note);

/// <summary>Regole sugli inviti, separate dagli endpoint per poterle testare.</summary>
public static class InviteRules
{
    public const int MaxDays = 90;
    public const int MaxUsesLimit = 500;

    public static InviteStatus Status(Invite invite, DateTime nowUtc) =>
        invite.RevokedAt is not null ? InviteStatus.Disattivato
        : invite.UseCount >= invite.MaxUses ? InviteStatus.Esaurito
        : invite.ExpiresAt < nowUtc ? InviteStatus.Scaduto
        : InviteStatus.Attivo;

    /// <summary>
    /// Motivo per cui l'invito non si può usare, oppure null. Senza email controlla solo che l'invito sia
    /// ancora valido (per la pagina di registrazione, prima che l'utente scriva l'indirizzo).
    /// </summary>
    public static string? CheckRedeem(Invite? invite, string? email, DateTime nowUtc)
    {
        if (invite is null) return "Codice d'invito non valido.";
        switch (Status(invite, nowUtc))
        {
            case InviteStatus.Disattivato: return "Questo invito è stato disattivato.";
            case InviteStatus.Esaurito:
                return invite.MaxUses == 1 ? "Questo invito è già stato usato." : "Questo link ha raggiunto il numero massimo di iscrizioni.";
            case InviteStatus.Scaduto: return "Questo invito è scaduto: chiedine uno nuovo.";
        }
        if (email is not null && invite.Email is { } bound && !SameEmail(bound, email))
            return "Questo invito è riservato a un altro indirizzo: registrati con l'email a cui è arrivato.";
        return null;
    }

    public static bool SameEmail(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Valida la richiesta di creazione. Restituisce l'errore da mostrare, oppure null e l'invito da creare.</summary>
    public static string? Validate(int? days, int? maxUses, string? email, string? mailingList, string? note,
        bool mailEnabled, out InviteDraft draft)
    {
        draft = null!;
        var cleanEmail = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        var cleanList = string.IsNullOrWhiteSpace(mailingList) ? null : mailingList.Trim().ToLowerInvariant();
        var uses = maxUses ?? 1;

        if (days is < 1 or > MaxDays) return $"La durata deve essere tra 1 e {MaxDays} giorni.";
        if (uses < 1 || uses > MaxUsesLimit) return $"Il numero di persone deve essere tra 1 e {MaxUsesLimit}.";
        if (cleanEmail is not null && cleanList is not null) return "Scegli se inviare l'invito a una persona o a una mailing list, non a entrambe.";
        if (cleanEmail is not null)
        {
            if (!MailgunSettings.IsValidAddress(cleanEmail)) return "L'indirizzo email non è valido.";
            if (uses != 1) return "Un invito inviato a una persona vale per una sola registrazione.";
        }
        if (cleanList is not null && !MailgunSettings.IsValidAddress(cleanList)) return "L'indirizzo della mailing list non è valido.";
        if ((cleanEmail ?? cleanList) is not null && !mailEnabled)
            return "Invio email non configurato: imposta MAILGUN_API_KEY e MAILGUN_DOMAIN, oppure crea l'invito senza email e copia il link.";

        var cleanNote = note?.Trim() is { Length: > 0 } n ? n[..Math.Min(n.Length, 100)] : null;
        draft = new InviteDraft(days ?? 7, uses, cleanEmail, cleanList, cleanNote);
        return null;
    }
}
