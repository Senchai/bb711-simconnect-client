--------------------------------------------------
ENGLISH (German below)
--------------------------------------------------


# BB711 SimConnect Bridge

This small Windows background application (`WinExe`, without a console window) reads the taxiway nodes (`TAXI_POINT`), segments (`TAXI_PATH`), names (`TAXI_NAME`), and runways (`RUNWAY`) of an airport directly from the running MSFS 2024 via **SimConnect (`RequestFacilityData`)**, including addon scenery.

It calculates the taxi-exit distances from the threshold for each runway and makes them available to the BB711 EFB App at:

`http://127.0.0.1:7117/api/airport?icao=EDDF`

When launched through the MSFS `exe.xml`, it runs completely invisibly (besides the taskbar icon) in the background, writes diagnostic messages to `BB711SimConnectBridge.log` alongside the `.exe`, and automatically shuts down when MSFS is closed.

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
- `--no-auto-exit` — keep running after MSFS has been closed (DONT DO IT I YOU DONT KNOW WHAT THIS MEANS)

## Browser Testing (while MSFS is running)

- Status: `http://127.0.0.1:7117/health`

If the bridge is not running, the BB711 EFB App automatically falls back to the BB711 database or the `FacilityLoader`.

## Verification (SHA-256 Checksum) - Both files available in BB711 Discord

To verify the integrity of the downloaded files, compare their SHA-256 hashes with the official checksums published in the BB711 Discord and the files.

- **File:** `BB711SimConnectBridge.zip`
- **SHA-256:** `2e2306f657135986d31672d61d26ce5d16a6f07bb321e47ab75bd1837ddae644`

- **File:** `bb711-efb-app.zip`
- **SHA-256:** `40608E573CBCF40D100A938912340B3A2DC433418CD66B3A1EAE6B965D562189`

Verification in Windows PowerShell:

```powershell
Get-FileHash .\BB711SimConnectBridge.zip -Algorithm SHA256
```

```powershell
Get-FileHash .\bb711-efb-app.zip -Algorithm SHA256
```



--------------------------------------------------
GERMAN
--------------------------------------------------

# BB711 SimConnect Bridge

Diese kleine Windows-Hintergrundanwendung (`WinExe`, mit **System-Tray-Icon** im Infobereich neben der Uhr) liest direkt über **SimConnect (`RequestFacilityData`)** die Taxiway-Knoten (`TAXI_POINT`), Segmente (`TAXI_PATH`), Namen (`TAXI_NAME`) und Runways (`RUNWAY`) eines Airports aus dem laufenden MSFS 2024 (inklusive Addon-Szenerien), berechnet für jede Runway die Taxi-Exit-Distanzen ab Threshold und stellt sie unter `http://127.0.0.1:7117/api/airport?icao=EDDF` für die BB711 EFB App bereit.

Startet sie manuell oder über die MSFS `exe.xml`, läuft sie ohne Konsolenfenster im Infobereich (Rechtsklick auf das Tray-Icon für Status, Log-Datei oder *Exit*), verhindert per **Single-Instance-Mutex** versehentliche Doppelstarts, schreibt Diagnosemeldungen in `BB711SimConnectBridge.log` neben der `.exe` und beendet sich automatisch, sobald der MSFS geschlossen wird oder unerwartet beendet/abstürzt (CTD).

## Voraussetzungen

- Windows 10/11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- MSFS 2024 SDK installiert (Standardpfad `C:\MSFS 2024 SDK`, alternativ Umgebungsvariable `MSFS_SDK` setzen)

## Bauen & Publishen

```powershell
cd Tools\BB711SimConnectBridge
dotnet publish -c Release -o .\dist
```

Im Zielordner (`dist`) liegen danach nur `BB711SimConnectBridge.exe`, `Microsoft.FlightSimulator.SimConnect.dll` und `SimConnect.dll` (eigenständig ohne .NET-8-Vorinstallation und ohne Sprachordner).

Optionale Startparameter:

- `--port 7117` — anderen HTTP-Port verwenden
- `--no-auto-exit` — beim Beenden des MSFS weiterlaufen

## Test im Browser (während MSFS läuft)

- Status: `http://127.0.0.1:7117/health`
- Airport-Exits: `http://127.0.0.1:7117/api/airport?icao=EDDF`

Wenn die Bridge nicht läuft, greift die BB711 EFB App automatisch auf die BB711-Datenbank bzw. `FacilityLoader` zurück.


## Verifizierung (SHA-256 Checksumme) - Beide Files sind im BB711 Discord zu finden
Um die Integrität der heruntergeladenen Dateien zu überprüfen, kannst du deren SHA-256-Hash mit den offiziell im BB711 Discord veröffentlichten Prüfsummen und deren Dateien vergleichen.

* **Datei:** `BB711SimConnectBridge.zip`
* **SHA-256:** `2e2306f657135986d31672d61d26ce5d16a6f07bb321e47ab75bd1837ddae644`

- **File:** `bb711-efb-app.zip`
- **SHA-256:** `40608E573CBCF40D100A938912340B3A2DC433418CD66B3A1EAE6B965D562189`

Überprüfung in der Windows PowerShell:

```powershell
Get-FileHash .\BB711SimConnectBridge.zip -Algorithm SHA256
```

```powershell
Get-FileHash .\bb711-efb-app.zip -Algorithm SHA256
```
