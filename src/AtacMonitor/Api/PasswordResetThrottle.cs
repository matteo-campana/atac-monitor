// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Concurrent;

namespace AtacMonitor.Api;

/// <summary>
/// Al massimo un'email di reset per account ogni <see cref="Interval"/>: chi conosce l'email di qualcuno
/// non può riempirgli la casella. In memoria: dopo un riavvio si riparte da zero, e va bene così.
/// </summary>
public sealed class PasswordResetThrottle
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastSent = new();

    /// <summary>true se si può inviare adesso (e registra l'invio), false se è troppo presto.</summary>
    public bool TryAcquire(string userId, DateTimeOffset now)
    {
        // Pulizia occasionale delle voci vecchie, così il dizionario non cresce all'infinito.
        if (_lastSent.Count > 1000)
        {
            foreach (var (key, at) in _lastSent)
                if (now - at >= Interval) _lastSent.TryRemove(key, out _);
        }

        while (true)
        {
            if (!_lastSent.TryGetValue(userId, out var last))
            {
                if (_lastSent.TryAdd(userId, now)) return true;
                continue;
            }
            if (now - last < Interval) return false;
            if (_lastSent.TryUpdate(userId, now, last)) return true;
        }
    }
}
