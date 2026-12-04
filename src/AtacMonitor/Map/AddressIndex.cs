// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AtacMonitor.Geo;
using AtacMonitor.Map.VectorTile;

namespace AtacMonitor.Map;

public sealed record GeocodeResult(string Label, string? Detail, double Lat, double Lon, string Kind, bool Exact);

/// <summary>
/// Ricerca di indirizzi e luoghi costruita dai dati della mappa locale (vie, numeri civici, luoghi con nome).
/// Funziona senza servizi esterni: l'indirizzo cercato non esce dal server.
/// I numeri civici nella mappa non indicano la via: si assegnano alla via con nome più vicina.
/// </summary>
public sealed partial class AddressIndex
{
    private const double GridCell = 0.001;          // ~100 m
    private const double HouseNumberMaxMeters = 60;  // distanza massima civico-via
    private const double StreetClusterDegrees = 0.012; // stesse vie con lo stesso nome ma lontane = vie diverse

    private sealed class Street
    {
        public required string Name;
        public required string[] Tokens;
        public required string?[] Canon;
        public required string Normalized;
        public readonly List<(double Lat, double Lon)> Vertices = [];
        public readonly Dictionary<string, (double Lat, double Lon)> Numbers = new(StringComparer.Ordinal);
        public (double Lat, double Lon) Center;
    }

    private sealed record Poi(string Name, string Normalized, string[] Tokens, string?[] Canon, string Kind, double Lat, double Lon);

    private readonly List<Street> _streets = [];
    private readonly List<Poi> _pois = [];
    private readonly List<Poi> _areas = [];
    private readonly Dictionary<(int, int), List<(int Street, double ALat, double ALon, double BLat, double BLon)>> _grid = [];

    public int StreetCount => _streets.Count;
    public int PoiCount => _pois.Count;
    public int HouseNumberCount => _streets.Sum(s => s.Numbers.Count);

    // ======================= Costruzione =======================

    public static AddressIndex Build(string pmtilesPath)
    {
        var index = new AddressIndex();
        using var reader = new PmtilesReader(pmtilesPath);

        var lines = new Dictionary<string, List<List<(double Lat, double Lon)>>>(StringComparer.Ordinal);
        var numbers = new List<(string Number, double Lat, double Lon)>();
        var seenPoints = new HashSet<(string, long, long)>();

        foreach (var (z, x, y, data) in reader.TilesAtZoom(reader.MaxZoom))
        {
            var tile = Tile.Parser.ParseFrom(data);
            foreach (var layer in tile.Layers)
            {
                if (layer.Name is not ("roads" or "pois" or "buildings")) continue;
                foreach (var feature in layer.Features)
                {
                    var props = Properties(layer, feature);
                    switch (layer.Name)
                    {
                        case "roads":
                            {
                                if (!props.TryGetValue("name", out var name) || name.Length == 0) continue;
                                if (props.GetValueOrDefault("kind") is "rail" or "ferry" or "aerialway") continue;
                                foreach (var part in Geometry(feature, layer.Extent, z, x, y))
                                    if (part.Count >= 2)
                                        (lines.TryGetValue(name, out var list) ? list : lines[name] = []).Add(part);
                                break;
                            }
                        case "pois":
                            {
                                var name = props.GetValueOrDefault("name:it") is { Length: > 0 } it ? it : props.GetValueOrDefault("name");
                                if (string.IsNullOrWhiteSpace(name)) continue;
                                var (lat, lon) = Centroid(Geometry(feature, layer.Extent, z, x, y));
                                if (!seenPoints.Add((name, (long)(lat * 2000), (long)(lon * 2000)))) continue; // ~50 m
                                var kind = props.GetValueOrDefault("kind") ?? "";
                                var detail = props.GetValueOrDefault("kind_detail") ?? "";
                                if (IgnoredKinds.Contains(kind) || IgnoredKinds.Contains(detail)) continue;
                                var norm = Normalize(name);
                                var tokens = Tokens(norm);
                                var poi = new Poi(name, norm, tokens, CanonTokens(tokens), detail.Length > 0 ? detail : kind, lat, lon);
                                if (kind is "neighbourhood" or "suburb" or "quarter" or "place" or "locality" or "village" or "town" or "hamlet" || detail is "neighbourhood" or "suburb" or "quarter")
                                    index._areas.Add(poi);
                                index._pois.Add(poi);
                                break;
                            }
                        case "buildings":
                            {
                                if (!props.TryGetValue("addr_housenumber", out var number) || number.Length == 0) continue;
                                var (lat, lon) = Centroid(Geometry(feature, layer.Extent, z, x, y));
                                var n = NormalizeNumber(number);
                                if (seenPoints.Add(("#" + n, (long)(lat * 20000), (long)(lon * 20000)))) numbers.Add((n, lat, lon));
                                break;
                            }
                    }
                }
            }
        }

        index.BuildStreets(lines);
        index.AssignNumbers(numbers);
        return index;
    }

    private void BuildStreets(Dictionary<string, List<List<(double Lat, double Lon)>>> lines)
    {
        foreach (var (name, parts) in lines)
        {
            // Raggruppa i tratti con lo stesso nome che si toccano (o quasi): "Via Roma" a Ostia e altrove restano distinte.
            var clusters = new List<StreetCluster>();
            foreach (var part in parts)
            {
                var merged = new StreetCluster(part);
                // Tutti i gruppi vicini a questo tratto confluiscono in un unico gruppo.
                for (var c = clusters.Count - 1; c >= 0; c--)
                {
                    if (!clusters[c].Near(merged)) continue;
                    merged.Absorb(clusters[c]);
                    clusters.RemoveAt(c);
                }
                clusters.Add(merged);
            }

            var norm = Normalize(name);
            var tokens = Tokens(norm);
            foreach (var cluster in clusters)
            {
                var street = new Street { Name = name, Normalized = norm, Tokens = tokens, Canon = CanonTokens(tokens) };
                var idx = _streets.Count;
                _streets.Add(street);
                foreach (var part in cluster.Parts)
                {
                    street.Vertices.AddRange(part);
                    for (var i = 0; i < part.Count - 1; i++) AddSegment(idx, part[i], part[i + 1]);
                }
                var avgLat = street.Vertices.Average(v => v.Lat);
                var avgLon = street.Vertices.Average(v => v.Lon);
                street.Center = street.Vertices.MinBy(v => (v.Lat - avgLat) * (v.Lat - avgLat) + (v.Lon - avgLon) * (v.Lon - avgLon));
            }
        }
    }

    private sealed class StreetCluster
    {
        public readonly List<List<(double Lat, double Lon)>> Parts = [];
        public double MinLat = double.MaxValue, MinLon = double.MaxValue, MaxLat = double.MinValue, MaxLon = double.MinValue;

        public StreetCluster(List<(double Lat, double Lon)> part)
        {
            Parts.Add(part);
            foreach (var (lat, lon) in part)
            {
                MinLat = Math.Min(MinLat, lat); MaxLat = Math.Max(MaxLat, lat);
                MinLon = Math.Min(MinLon, lon); MaxLon = Math.Max(MaxLon, lon);
            }
        }

        public bool Near(StreetCluster o) =>
            o.MinLat <= MaxLat + StreetClusterDegrees && o.MaxLat >= MinLat - StreetClusterDegrees &&
            o.MinLon <= MaxLon + StreetClusterDegrees && o.MaxLon >= MinLon - StreetClusterDegrees;

        public void Absorb(StreetCluster o)
        {
            Parts.AddRange(o.Parts);
            MinLat = Math.Min(MinLat, o.MinLat); MaxLat = Math.Max(MaxLat, o.MaxLat);
            MinLon = Math.Min(MinLon, o.MinLon); MaxLon = Math.Max(MaxLon, o.MaxLon);
        }
    }

    private void AddSegment(int street, (double Lat, double Lon) a, (double Lat, double Lon) b)
    {
        int y0 = Cell(Math.Min(a.Lat, b.Lat)), y1 = Cell(Math.Max(a.Lat, b.Lat));
        int x0 = Cell(Math.Min(a.Lon, b.Lon)), x1 = Cell(Math.Max(a.Lon, b.Lon));
        for (var y = y0; y <= y1; y++)
            for (var x = x0; x <= x1; x++)
                (_grid.TryGetValue((y, x), out var list) ? list : _grid[(y, x)] = []).Add((street, a.Lat, a.Lon, b.Lat, b.Lon));
    }

    private void AssignNumbers(List<(string Number, double Lat, double Lon)> numbers)
    {
        foreach (var (number, lat, lon) in numbers)
        {
            var (street, distance) = NearestStreet(lat, lon);
            if (street < 0 || distance > HouseNumberMaxMeters) continue;
            _streets[street].Numbers.TryAdd(number, (lat, lon));
        }
    }

    private (int Street, double Meters) NearestStreet(double lat, double lon, int radiusCells = 1)
    {
        var best = (Street: -1, Meters: double.MaxValue);
        int cy = Cell(lat), cx = Cell(lon);
        for (var y = cy - radiusCells; y <= cy + radiusCells; y++)
            for (var x = cx - radiusCells; x <= cx + radiusCells; x++)
            {
                if (!_grid.TryGetValue((y, x), out var segments)) continue;
                foreach (var s in segments)
                {
                    var d = GeoMath.ProjectOnSegment(lat, lon, s.ALat, s.ALon, s.BLat, s.BLon).Distance;
                    if (d < best.Meters) best = (s.Street, d);
                }
            }
        return best;
    }

    private static int Cell(double degrees) => (int)Math.Floor(degrees / GridCell);

    // ======================= Ricerca =======================

    public IReadOnlyList<GeocodeResult> Search(string query, double? nearLat = null, double? nearLon = null, int limit = 8)
    {
        var normalized = Normalize(query);
        if (normalized.Length < 2) return [];
        var (streetPart, number) = SplitHouseNumber(normalized);
        var queryTokens = Tokens(streetPart);
        if (queryTokens.Length == 0) return [];
        var queryCanon = CanonTokens(queryTokens);

        var candidates = new List<(double Score, GeocodeResult Result)>();

        foreach (var street in _streets)
        {
            if (Match(queryTokens, queryCanon, street.Tokens, street.Canon, streetPart, street.Normalized) is not { } score) continue;
            score += 10 + (number is null ? 0 : 20);
            GeocodeResult result;
            if (number is null)
            {
                result = new GeocodeResult(street.Name, null, street.Center.Lat, street.Center.Lon, "street", true);
            }
            else if (street.Numbers.TryGetValue(number, out var p))
            {
                result = new GeocodeResult($"{street.Name} {number}", null, p.Lat, p.Lon, "address", true);
                score += 30;
            }
            else if (NearestNumber(street, number) is { } near)
            {
                result = new GeocodeResult($"{street.Name} {near.Number}", $"civico {number} non trovato, il più vicino", near.Lat, near.Lon, "address", false);
            }
            else
            {
                result = new GeocodeResult(street.Name, $"civico {number} non trovato", street.Center.Lat, street.Center.Lon, "street", false);
            }
            candidates.Add((score + Proximity(result, nearLat, nearLon), result));
        }

        if (number is null)
        {
            foreach (var poi in _pois)
            {
                if (Match(queryTokens, queryCanon, poi.Tokens, poi.Canon, streetPart, poi.Normalized) is not { } score) continue;
                score += poi.Kind is "station" or "train_station" or "attraction" or "neighbourhood" or "suburb" or "quarter" or "place" ? 8 : 0;
                var result = new GeocodeResult(poi.Name, KindLabel(poi.Kind), poi.Lat, poi.Lon, "poi", true);
                candidates.Add((score + Proximity(result, nearLat, nearLon), result));
            }
        }

        return candidates
            .OrderByDescending(c => c.Score)
            .Select(c => c.Result)
            .DistinctBy(r => (r.Label, Math.Round(r.Lat, 2), Math.Round(r.Lon, 2)))
            .Take(limit)
            .Select(r => r with { Detail = JoinDetail(r.Detail, AreaName(r.Lat, r.Lon)) })
            .ToList();
    }

    /// <summary>Indirizzo più vicino a un punto (per "parti da qui" toccando la mappa).</summary>
    public GeocodeResult? Reverse(double lat, double lon)
    {
        var (streetIdx, meters) = NearestStreet(lat, lon, radiusCells: 2);
        if (streetIdx < 0 || meters > 250) return null;
        var street = _streets[streetIdx];
        var best = street.Numbers
            .Select(kv => (kv.Key, kv.Value, Meters: GeoMath.Haversine(lat, lon, kv.Value.Lat, kv.Value.Lon)))
            .Where(x => x.Meters < 40)
            .OrderBy(x => x.Meters)
            .FirstOrDefault();
        var label = best.Key is null ? street.Name : $"{street.Name} {best.Key}";
        return new GeocodeResult(label, AreaName(lat, lon), lat, lon, best.Key is null ? "street" : "address", true);
    }

    /// <summary>
    /// Tutti i token della ricerca devono essere l'inizio di token diversi del nome (in qualsiasi ordine).
    /// Il punteggio premia la corrispondenza esatta e penalizza le parole in più.
    /// </summary>
    private static double? Match(string[] query, string?[] queryCanon, string[] name, string?[] nameCanon, string queryText, string nameText)
    {
        if (query.Length > name.Length) return null;
        Span<bool> used = stackalloc bool[name.Length];
        var exactTokens = 0;
        for (var qi = 0; qi < query.Length; qi++)
        {
            var q = query[qi];
            var found = -1;
            var exact = false;
            for (var i = 0; i < name.Length; i++)
            {
                if (used[i]) continue;
                // "4" = "quattro", "xx" = "venti", "ii" = "secondo"
                var sameNumber = queryCanon[qi] is { } cq && cq == nameCanon[i];
                if (sameNumber || name[i].Length == q.Length && name[i] == q) { found = i; exact = true; break; }
                if (found < 0 && name[i].StartsWith(q, StringComparison.Ordinal)) found = i;
            }
            if (found < 0) return null;
            used[found] = true;
            if (exact) exactTokens++;
        }
        double score = exactTokens * 4 - (name.Length - query.Length) * 3;
        if (nameText == queryText) score += 100;
        else if (nameText.StartsWith(queryText, StringComparison.Ordinal)) score += 40;
        else if (nameText.Contains(queryText, StringComparison.Ordinal)) score += 15;
        return score;
    }

    private static double Proximity(GeocodeResult r, double? lat, double? lon) =>
        // A parità di nome vince il più vicino; un nome esatto lontano (altro comune) scende sotto uno simile vicino.
        lat is null || lon is null ? 0 : -Math.Min(80, GeoMath.Haversine(lat.Value, lon.Value, r.Lat, r.Lon) / 1000 * 4);

    private static (string Number, double Lat, double Lon)? NearestNumber(Street street, string number)
    {
        if (!int.TryParse(LeadingDigits(number), out var wanted)) return null;
        (string Number, double Lat, double Lon)? best = null;
        var bestScore = int.MaxValue;
        foreach (var (n, p) in street.Numbers)
        {
            if (!int.TryParse(LeadingDigits(n), out var value)) continue;
            // Stesso lato della strada (pari/dispari) prima di tutto.
            var score = Math.Abs(value - wanted) + (value % 2 == wanted % 2 ? 0 : 10_000);
            if (score < bestScore) { bestScore = score; best = (n, p.Lat, p.Lon); }
        }
        return bestScore <= 10_000 + 40 ? best : null;
    }

    private string? AreaName(double lat, double lon)
    {
        Poi? best = null;
        var bestMeters = 2500d;
        foreach (var area in _areas)
        {
            var m = GeoMath.Haversine(lat, lon, area.Lat, area.Lon);
            if (m < bestMeters) { bestMeters = m; best = area; }
        }
        return best?.Name;
    }

    private static string? JoinDetail(string? a, string? b) =>
        string.IsNullOrEmpty(a) ? b : string.IsNullOrEmpty(b) ? a : $"{a} · {b}";

    private static string KindLabel(string kind) => kind switch
    {
        "station" or "train_station" => "Stazione",
        "bus_station" => "Autostazione",
        "attraction" => "Luogo d'interesse",
        "neighbourhood" or "suburb" or "quarter" or "place" => "Zona",
        "hospital" => "Ospedale",
        "clinic" => "Clinica",
        "university" or "college" => "Università",
        "school" or "kindergarten" => "Scuola",
        "park" or "garden" => "Parco",
        "museum" => "Museo",
        "theatre" or "cinema" => "Spettacoli",
        "supermarket" => "Supermercato",
        "marketplace" => "Mercato",
        "place_of_worship" => "Chiesa",
        "stadium" or "sports_centre" => "Sport",
        "post_office" => "Ufficio postale",
        "bus_stop" or "stop" or "platform" or "stop_position" => "Fermata",
        "tram_stop" => "Fermata tram",
        "subway_entrance" or "subway" => "Metro",
        "cafe" or "bar" => "Bar",
        "restaurant" or "fast_food" => "Ristorante",
        "hotel" or "hostel" or "guest_house" => "Hotel",
        "christian" or "church" => "Chiesa",
        "memorial" or "monument" => "Monumento",
        "shop" or "retail" => "Negozio",
        "bank" => "Banca",
        "parking" => "Parcheggio",
        "pharmacy" => "Farmacia",
        "library" => "Biblioteca",
        "townhall" => "Uffici pubblici",
        "" => "",
        _ => char.ToUpperInvariant(kind[0]) + kind[1..].Replace('_', ' '),
    };

    // ======================= Testo =======================

    /// <summary>Minuscole, senza accenti né punteggiatura, con le abbreviazioni romane più comuni espanse.</summary>
    public static string Normalize(string text)
    {
        var s = text.ToLowerInvariant().Replace('’', '\'');
        s = Abbreviations().Replace(s, m => AbbreviationMap[m.Groups[1].Value.Replace(" ", "")]);
        var decomposed = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var space = false;
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) { sb.Append(c); space = false; }
            else if (!space && sb.Length > 0) { sb.Append(' '); space = true; }
        }
        return sb.ToString().Trim();
    }

    private static readonly Dictionary<string, string> AbbreviationMap = new()
    {
        ["p.za"] = "piazza ",
        ["p.zza"] = "piazza ",
        ["pza"] = "piazza ",
        ["p.le"] = "piazzale ",
        ["ple"] = "piazzale ",
        ["v.le"] = "viale ",
        ["vle"] = "viale ",
        ["l.go"] = "largo ",
        ["lgo"] = "largo ",
        ["c.so"] = "corso ",
        ["cso"] = "corso ",
        ["l.re"] = "lungotevere ",
        ["lgt"] = "lungotevere ",
        ["lungotev."] = "lungotevere ",
        ["v.lo"] = "vicolo ",
        ["circ.ne"] = "circonvallazione ",
        ["cir.ne"] = "circonvallazione ",
        ["staz.ne"] = "stazione ",
        ["v."] = "via ",
    };

    [GeneratedRegex(@"(?<![\p{L}\d])(p\.za|p\.zza|pza|p\.le|ple|v\.le|vle|l\.go|lgo|c\.so|cso|l\.re|lgt|lungotev\.|v\.lo|circ\.ne|cir\.ne|staz\.ne|v\.)(?![\p{L}\d])\s*", RegexOptions.CultureInvariant)]
    private static partial Regex Abbreviations();

    private static readonly HashSet<string> IgnoredKinds = new(StringComparer.Ordinal)
    {
        "proposed", "construction", "motorway_junction", "disused", "abandoned", "razed",
    };

    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.Ordinal)
    {
        ["uno"] = 1,
        ["due"] = 2,
        ["tre"] = 3,
        ["quattro"] = 4,
        ["cinque"] = 5,
        ["sei"] = 6,
        ["sette"] = 7,
        ["otto"] = 8,
        ["nove"] = 9,
        ["dieci"] = 10,
        ["undici"] = 11,
        ["dodici"] = 12,
        ["tredici"] = 13,
        ["quattordici"] = 14,
        ["quindici"] = 15,
        ["sedici"] = 16,
        ["diciassette"] = 17,
        ["diciotto"] = 18,
        ["diciannove"] = 19,
        ["venti"] = 20,
        ["ventuno"] = 21,
        ["ventidue"] = 22,
        ["ventitre"] = 23,
        ["ventiquattro"] = 24,
        ["venticinque"] = 25,
        ["ventisei"] = 26,
        ["ventisette"] = 27,
        ["ventotto"] = 28,
        ["ventinove"] = 29,
        ["trenta"] = 30,
        ["trentuno"] = 31,
        ["primo"] = 1,
        ["secondo"] = 2,
        ["terzo"] = 3,
        ["quarto"] = 4,
        ["quinto"] = 5,
        ["sesto"] = 6,
        ["settimo"] = 7,
        ["ottavo"] = 8,
        ["nono"] = 9,
        ["decimo"] = 10,
        ["undicesimo"] = 11,
        ["dodicesimo"] = 12,
        ["tredicesimo"] = 13,
    };

    /// <summary>Forma canonica dei numeri ("4", "quattro", "iv" → "#4"); null per le altre parole.</summary>
    internal static string? Canon(string token)
    {
        if (token.Length is > 0 and <= 3 && token.All(char.IsDigit)) return "#" + int.Parse(token, CultureInfo.InvariantCulture);
        if (NumberWords.TryGetValue(token, out var n)) return "#" + n;
        if (token.Length is >= 2 and <= 6 && token.All(c => c is 'i' or 'v' or 'x') && Roman(token) is > 0 and var r) return "#" + r;
        return null;
    }

    private static string?[] CanonTokens(string[] tokens) => tokens.Select(Canon).ToArray();

    private static int Roman(string s)
    {
        var total = 0;
        for (var i = 0; i < s.Length; i++)
        {
            var v = s[i] switch { 'i' => 1, 'v' => 5, _ => 10 };
            var next = i + 1 < s.Length ? s[i + 1] switch { 'i' => 1, 'v' => 5, _ => 10 } : 0;
            total += v < next ? -v : v;
        }
        return total;
    }

    private static string[] Tokens(string normalized) =>
        normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>"via appia nuova 123" → ("via appia nuova", "123"); "via 4 novembre" resta senza civico.</summary>
    internal static (string Street, string? Number) SplitHouseNumber(string normalized)
    {
        var tokens = Tokens(normalized);
        if (tokens.Length >= 2)
        {
            var last = tokens[^1];
            var number = last;
            var take = tokens.Length - 1;
            // "12 a" → "12a"
            if (last.Length == 1 && char.IsLetter(last[0]) && tokens.Length >= 3 && tokens[^2].All(char.IsDigit))
            {
                number = tokens[^2] + last;
                take = tokens.Length - 2;
            }
            if (number.Length > 0 && char.IsDigit(number[0]) && number.Length <= 6 && LeadingDigits(number).Length >= number.Length - 1)
                return (string.Join(' ', tokens[..take]), number);
        }
        return (normalized, null);
    }

    internal static string NormalizeNumber(string number) =>
        new(number.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    private static string LeadingDigits(string s) => new(s.TakeWhile(char.IsDigit).ToArray());

    // ======================= Decodifica delle tile =======================

    private static Dictionary<string, string> Properties(Tile.Types.Layer layer, Tile.Types.Feature feature)
    {
        var props = new Dictionary<string, string>(feature.Tags.Count / 2, StringComparer.Ordinal);
        for (var i = 0; i + 1 < feature.Tags.Count; i += 2)
        {
            var key = layer.Keys[(int)feature.Tags[i]];
            var value = layer.Values[(int)feature.Tags[i + 1]];
            props[key] = value.HasStringValue ? value.StringValue
                : value.HasIntValue ? value.IntValue.ToString(CultureInfo.InvariantCulture)
                : value.HasUintValue ? value.UintValue.ToString(CultureInfo.InvariantCulture)
                : value.HasSintValue ? value.SintValue.ToString(CultureInfo.InvariantCulture)
                : value.HasDoubleValue ? value.DoubleValue.ToString(CultureInfo.InvariantCulture)
                : value.HasFloatValue ? value.FloatValue.ToString(CultureInfo.InvariantCulture)
                : value.HasBoolValue ? (value.BoolValue ? "true" : "false") : "";
        }
        return props;
    }

    /// <summary>Decodifica i comandi di geometria MVT in coordinate geografiche (una lista per parte/anello).</summary>
    internal static List<List<(double Lat, double Lon)>> Geometry(Tile.Types.Feature feature, uint extent, int z, int x, int y)
    {
        var parts = new List<List<(double Lat, double Lon)>>();
        List<(double, double)>? current = null;
        long cx = 0, cy = 0;
        var n = (double)(1L << z);
        var g = feature.Geometry;
        for (var i = 0; i < g.Count;)
        {
            var command = g[i] & 7;
            var count = (int)(g[i] >> 3);
            i++;
            if (command == 7) continue; // ClosePath
            for (var k = 0; k < count && i + 1 < g.Count; k++)
            {
                cx += ZigZag(g[i++]);
                cy += ZigZag(g[i++]);
                if (command == 1 || current is null) parts.Add(current = []);
                var gx = (x + cx / (double)extent) / n;
                var gy = (y + cy / (double)extent) / n;
                var lon = gx * 360 - 180;
                var lat = Math.Atan(Math.Sinh(Math.PI * (1 - 2 * gy))) * 180 / Math.PI;
                current.Add((lat, lon));
            }
        }
        return parts;
    }

    private static long ZigZag(uint v) => (v >> 1) ^ -(long)(v & 1);

    private static (double Lat, double Lon) Centroid(List<List<(double Lat, double Lon)>> parts)
    {
        var first = parts.FirstOrDefault(p => p.Count > 0);
        if (first is null) return (0, 0);
        return (first.Average(p => p.Lat), first.Average(p => p.Lon));
    }
}
