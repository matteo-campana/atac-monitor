# Componenti e dati di terze parti

Bus Roma è distribuito con licenza [AGPL-3.0-or-later](LICENSE). Include o usa i componenti seguenti,
ognuno con la propria licenza.

## Codice incluso nel repository

| Componente | Dove | Licenza |
|---|---|---|
| [Leaflet](https://leafletjs.com) 1.9.4 | `src/AtacMonitor/wwwroot/lib/leaflet/` | BSD-2-Clause ([testo](src/AtacMonitor/wwwroot/lib/leaflet/LICENSE)) |
| [protomaps-leaflet](https://github.com/protomaps/protomaps-leaflet) 5.1.0 | `src/AtacMonitor/wwwroot/lib/protomaps-leaflet/` | BSD-3-Clause ([testo](src/AtacMonitor/wwwroot/lib/protomaps-leaflet/LICENSE)) |
| [GTFS Realtime](https://gtfs.org/realtime/) `gtfs-realtime.proto` | `src/AtacMonitor/Protos/` | Apache-2.0 (intestazione nel file) |
| [Mapbox Vector Tile Specification](https://github.com/mapbox/vector-tile-spec) 2.1 (messaggi di `vector_tile.proto`) | `src/AtacMonitor/Protos/` | CC BY 3.0 US |

## Pacchetti NuGet

Si scaricano durante la compilazione e non sono inclusi nel repository.

| Pacchetto | Licenza |
|---|---|
| ASP.NET Core, Entity Framework Core, ASP.NET Core Identity | MIT |
| Google.Protobuf | BSD-3-Clause |
| Grpc.Tools (solo in compilazione) | Apache-2.0 |
| xUnit, Microsoft.NET.Test.Sdk, coverlet (solo test) | Apache-2.0 / MIT |

## Strumenti usati nella build Docker

| Strumento | Licenza |
|---|---|
| [go-pmtiles](https://github.com/protomaps/go-pmtiles) (estrazione della mappa) | BSD-3-Clause |

## Dati

| Dati | Fonte | Condizioni |
|---|---|---|
| Orari e posizioni dei mezzi (GTFS e GTFS-Realtime) | [Roma Servizi per la Mobilità](https://romamobilita.it/it/tecnologie/open-data), open data | Vedi le condizioni d'uso pubblicate da Roma Mobilità |
| Mappa e indirizzi | © [OpenStreetMap](https://www.openstreetmap.org/copyright), tramite i dati di base di [Protomaps](https://protomaps.com) | ODbL 1.0: l'attribuzione «© OpenStreetMap» è mostrata sulla mappa |
