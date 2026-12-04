# syntax=docker/dockerfile:1

# ---------- Mappa di Roma (strade, nomi, edifici: niente immagini satellitari) ----------
# Estrae l'area di Roma dalla mappa mondiale di Protomaps (dati OpenStreetMap) in un unico file PMTiles.
# Si scaricano solo i pezzi che servono, non l'intero pianeta.
FROM alpine:3.22 AS map
ARG PMTILES_VERSION=1.31.2
# Area: lon min, lat min, lon max, lat max (tutto il Comune di Roma, Ostia compresa).
ARG MAP_BBOX=12.23,41.65,12.86,42.10
ARG MAP_MAXZOOM=15
# Data della mappa di Protomaps (es. 20261203). Vuoto = la più recente disponibile.
ARG MAP_BUILD=
RUN apk add --no-cache curl jq ca-certificates \
 && curl -fsSL "https://github.com/protomaps/go-pmtiles/releases/download/v${PMTILES_VERSION}/go-pmtiles_${PMTILES_VERSION}_Linux_x86_64.tar.gz" \
    | tar -xz -C /usr/local/bin pmtiles
RUN set -e; \
    build="${MAP_BUILD:-$(curl -fsSL https://build-metadata.protomaps.dev/builds.json | jq -r 'sort_by(.key) | last | .key' | sed 's/\.pmtiles$//')}"; \
    echo "Mappa Protomaps del ${build}"; \
    mkdir -p /map; \
    pmtiles extract "https://build.protomaps.com/${build}.pmtiles" /map/roma.pmtiles \
        --bbox="${MAP_BBOX}" --maxzoom="${MAP_MAXZOOM}" --download-threads=4; \
    pmtiles show /map/roma.pmtiles | head -20

# ---------- Compilazione ----------
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY src/AtacMonitor/AtacMonitor.csproj src/AtacMonitor/
RUN dotnet restore src/AtacMonitor/AtacMonitor.csproj
COPY src/AtacMonitor/ src/AtacMonitor/
RUN dotnet publish src/AtacMonitor/AtacMonitor.csproj -c Release -o /app --no-restore /p:UseAppHost=false

# ---------- Esecuzione ----------
FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    Atac__DataDir=/data \
    TZ=Europe/Rome \
    # Un solo heap del GC: l'app è piccola e così usa molta meno RAM.
    DOTNET_gcServer=0 \
    DOTNET_GCConserveMemory=5
RUN mkdir -p /data && chown app:app /data
COPY --from=map /map/roma.pmtiles /app/map/roma.pmtiles
COPY --from=build /app .
USER app
VOLUME /data
EXPOSE 8080
HEALTHCHECK --interval=60s --timeout=10s --start-period=180s --retries=3 \
    CMD ["dotnet", "AtacMonitor.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "AtacMonitor.dll"]
