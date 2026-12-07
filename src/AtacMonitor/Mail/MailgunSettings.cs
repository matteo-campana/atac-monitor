// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Net.Mail;
using System.Text.RegularExpressions;

namespace AtacMonitor.Mail;

/// <summary>Configurazione di Mailgun già validata: indirizzo delle API, dominio di invio e mittente.</summary>
public sealed partial record MailgunSettings(string ApiKey, string Domain, string Region, string ApiBase, string Sender)
{
    public static MailgunSettings? From(string? apiKey, string? domain, string? region, string? from)
    {
        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(domain)) return null;
        var cleanDomain = domain.Trim().ToLowerInvariant();
        if (!DomainPattern().IsMatch(cleanDomain)) return null;

        var cleanRegion = string.IsNullOrWhiteSpace(region) ? "us" : region.Trim().ToLowerInvariant();
        var apiBase = cleanRegion switch
        {
            "us" => "https://api.mailgun.net",
            "eu" => "https://api.eu.mailgun.net",
            _ => null,
        };
        if (apiBase is null) return null;

        string sender;
        if (string.IsNullOrWhiteSpace(from))
        {
            sender = $"Bus Roma <noreply@{cleanDomain}>";
        }
        else
        {
            if (!TryParseAddress(from, allowDisplayName: true, out var address)) return null;
            sender = address.ToString();
        }
        return new MailgunSettings(apiKey.Trim(), cleanDomain, cleanRegion, apiBase, sender);
    }

    /// <summary>Senza la chiave API, così non finisce nei log per sbaglio.</summary>
    public override string ToString() => $"Mailgun {{ Domain = {Domain}, Region = {Region}, Sender = {Sender} }}";

    /// <summary>Indirizzo email semplice e valido (niente nome visualizzato, niente a capo).</summary>
    public static bool IsValidAddress(string? value) => TryParseAddress(value, allowDisplayName: false, out _);

    private static bool TryParseAddress(string? value, bool allowDisplayName, out MailAddress address)
    {
        address = null!;
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 256 || text.Any(char.IsControl)) return false;
        if (!MailAddress.TryCreate(text, out var parsed) || parsed is null) return false;
        if (!allowDisplayName && (parsed.DisplayName.Length > 0 || !string.Equals(parsed.Address, text, StringComparison.OrdinalIgnoreCase))) return false;
        if (!parsed.Host.Contains('.')) return false;
        address = parsed;
        return true;
    }

    [GeneratedRegex(@"^(?=.{3,253}$)([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}$")]
    private static partial Regex DomainPattern();
}
