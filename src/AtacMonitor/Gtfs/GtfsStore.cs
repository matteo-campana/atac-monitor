// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

namespace AtacMonitor.Gtfs;

/// <summary>Contiene il modello GTFS corrente. Il modello viene sostituito in blocco quando arriva un nuovo import.</summary>
public sealed class GtfsStore
{
    private volatile GtfsData? _data;

    public GtfsData? Current => _data;

    public bool IsReady => _data is not null;

    public string Status { get; set; } = "In attesa del primo caricamento";

    public event Action<GtfsData>? Replaced;

    public void Replace(GtfsData data)
    {
        _data = data;
        Replaced?.Invoke(data);
    }
}

public sealed class GtfsNotReadyException() : Exception("I dati delle linee sono ancora in caricamento, riprova tra poco.");
