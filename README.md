--------------------------------------------------
GERMAN
--------------------------------------------------

# BB711 SimConnect Bridge (C# Konsolenapp)

Diese kleine Windows-Konsolenapp liest direkt über **SimConnect (`RequestFacilityData`)** die Taxiway-Knoten (`TAXI_POINT`), Segmente (`TAXI_PATH`), Namen (`TAXI_NAME`) und Runways (`RUNWAY`) eines Airports aus dem laufenden MSFS 2024 (inklusive Addon-Szenerien), berechnet für jede Runway die Taxi-Exit-Distanzen ab Threshold und stellt sie unter `http://127.0.0.1:7117/api/airport?icao=EDDF` für die BB711 EFB App bereit.

## Voraussetzungen

- Windows 10/11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- MSFS 2024 SDK installiert (Standardpfad `C:\MSFS 2024 SDK`, alternativ Umgebungsvariable `MSFS_SDK` setzen)

## Bauen & Starten

```powershell
cd BB711SimConnectBridge
dotnet publish -c Release -o .\dist 
```

Optional anderer Port:

```powershell
dotnet run -c Release -- --port 7117
```

## Test im Browser (während MSFS läuft)

- Status: `http://127.0.0.1:7117/health`
- Airport-Exits: `http://127.0.0.1:7117/api/airport?icao=EDDF`

Wenn die Konsolenapp nicht läuft, greift die BB711 EFB App automatisch auf die BB711-Datenbank bzw. `FacilityLoader` zurück.
2e2306f657135986d31672d61d26ce5d16a6f07bb321e47ab75bd1837ddae644


--------------------------------------------------
ENGLISH
--------------------------------------------------


# BB711 SimConnect Bridge

This small Windows background application (`WinExe`, without a console window) reads the taxiway nodes (`TAXI_POINT`), segments (`TAXI_PATH`), names (`TAXI_NAME`), and runways (`RUNWAY`) of an airport directly from the running MSFS 2024 via **SimConnect (`RequestFacilityData`)**, including addon scenery.

It calculates the taxi-exit distances from the threshold for each runway and makes them available to the BB711 EFB App at:

`http://127.0.0.1:7117/api/airport?icao=EDDF`

When launched through the MSFS `exe.xml`, it runs completely invisibly in the background, writes diagnostic messages to `BB711SimConnectBridge.log` alongside the `.exe`, and automatically shuts down when MSFS is closed.

## Requirements

- Windows 10/11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- MSFS 2024 SDK installed (default path: `C:\MSFS 2024 SDK`; alternatively, set the `MSFS_SDK` environment variable)

## Building & Running

```powershell
cd BB711SimConnectBridge
dotnet publish -c Release -o .\dist 
```

Optional parameters:

- `--port 7117` — use a different HTTP port
- `--no-auto-exit` — keep running after MSFS has been closed

## Browser Testing (while MSFS is running)

- Status: `http://127.0.0.1:7117/health`
- Airport exits: `http://127.0.0.1:7117/api/airport?icao=EDDF`

If the bridge is not running, the BB711 EFB App automatically falls back to the BB711 database or the `FacilityLoader`.
