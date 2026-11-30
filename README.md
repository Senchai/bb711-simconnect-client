# BB711 SimConnect Bridge (C# Konsolenapp)

Diese kleine Windows-Konsolenapp liest direkt über **SimConnect (`RequestFacilityData`)** die Taxiway-Knoten (`TAXI_POINT`), Segmente (`TAXI_PATH`), Namen (`TAXI_NAME`) und Runways (`RUNWAY`) eines Airports aus dem laufenden MSFS 2024 (inklusive Addon-Szenerien), berechnet für jede Runway die Taxi-Exit-Distanzen ab Threshold und stellt sie unter `http://127.0.0.1:7117/api/airport?icao=EDDF` für die BB711 EFB App bereit.

## Voraussetzungen

- Windows 10/11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- MSFS 2024 SDK installiert (Standardpfad `C:\MSFS 2024 SDK`, alternativ Umgebungsvariable `MSFS_SDK` setzen)

## Bauen & Starten

```powershell
cd Tools\BB711SimConnectBridge
dotnet build -c Release
dotnet run -c Release
```

Optional anderer Port:

```powershell
dotnet run -c Release -- --port 7117
```

## Test im Browser (während MSFS läuft)

- Status: `http://127.0.0.1:7117/health`
- Airport-Exits: `http://127.0.0.1:7117/api/airport?icao=EDDF`

Wenn die Konsolenapp nicht läuft, greift die BB711 EFB App automatisch auf die BB711-Datenbank bzw. `FacilityLoader` zurück.
