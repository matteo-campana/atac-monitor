// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Text;

namespace AtacMonitor.Gtfs;

/// <summary>Lettore CSV minimale e veloce per i file GTFS (RFC 4180, campi tra virgolette su una riga).</summary>
public sealed class CsvReader : IDisposable
{
    private readonly TextReader _reader;
    private readonly Dictionary<string, int> _columns;
    private readonly List<string> _fields = new(16);
    private readonly StringBuilder _sb = new();

    public CsvReader(Stream stream)
    {
        _reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 1 << 16);
        var header = _reader.ReadLine() ?? string.Empty;
        Split(header);
        _columns = _fields
            .Select((name, i) => (name: name.Trim().TrimStart('﻿'), i))
            .ToDictionary(x => x.name, x => x.i, StringComparer.Ordinal);
    }

    public bool HasColumn(string name) => _columns.ContainsKey(name);

    /// <summary>Indice della colonna, oppure -1 se il file non la contiene.</summary>
    public int Column(string name) => _columns.TryGetValue(name, out var i) ? i : -1;

    public bool Read()
    {
        while (_reader.ReadLine() is { } line)
        {
            if (line.Length == 0) continue;
            Split(line);
            return true;
        }
        return false;
    }

    public string Get(int column) => column >= 0 && column < _fields.Count ? _fields[column] : string.Empty;

    public string this[string name] => Get(Column(name));

    private void Split(string line)
    {
        _fields.Clear();
        var i = 0;
        while (true)
        {
            if (i < line.Length && line[i] == '"')
            {
                _sb.Clear();
                i++;
                while (i < line.Length)
                {
                    if (line[i] == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"') { _sb.Append('"'); i += 2; continue; }
                        i++;
                        break;
                    }
                    _sb.Append(line[i++]);
                }
                // Ignora eventuali caratteri tra la virgoletta di chiusura e la virgola.
                while (i < line.Length && line[i] != ',') i++;
                _fields.Add(_sb.ToString());
            }
            else
            {
                var comma = line.IndexOf(',', i);
                var end = comma < 0 ? line.Length : comma;
                _fields.Add(line[i..end]);
                i = end;
            }

            if (i >= line.Length) break;
            i++; // salta la virgola
            if (i == line.Length) { _fields.Add(string.Empty); break; }
        }
    }

    public void Dispose() => _reader.Dispose();
}
