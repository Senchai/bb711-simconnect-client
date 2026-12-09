--------------------------------------------------
ENGLISH (German below)
--------------------------------------------------

# BB711 SimConnect Bridge

This small Windows background application (`WinExe`, with a **system tray icon** in the notification area next to the clock) uses **SimConnect (`RequestFacilityData`)** to directly retrieve an airport's taxiway nodes (`TAXI_POINT`), segments (`TAXI_PATH`), names (`TAXI_NAME`), and runways (`RUNWAY`) from the currently running MSFS 2024 installation (including addon scenery). It calculates taxiway exit distances from the threshold for each runway and makes the data available to the BB711 EFB App via `http://127.0.0.1:7117/api/airport?icao=EDDF`.

Whether launched manually or through the MSFS `exe.xml`, the application runs in the system tray without opening a console window (right-click the tray icon to access the status, log file, or *Exit* options). It uses a **single-instance mutex** to prevent accidental duplicate instances, writes diagnostic messages to `BB711SimConnectBridge.log` alongside the `.exe`, and automatically shuts down when MSFS is closed or terminates unexpectedly (CTD).

## Requirements

- Windows 10/11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- MSFS 2024 SDK installed (default path: `C:\MSFS 2024 SDK`; alternatively, set the `MSFS_SDK` environment variable)

## Building & Publishing

```powershell
cd BB711SimConnectBridge
dotnet publish -c Release -o .\dist
```

The output directory (`dist`) will contain only `BB711SimConnectBridge.exe`, `Microsoft.FlightSimulator.SimConnect.dll`, and `SimConnect.dll` (a self-contained deployment that does not require a separate .NET 8 installation and contains no additional language folders).

Optional command-line arguments:

- `--port 7117` — use a different HTTP port
- `--no-auto-exit` — keep running after MSFS shuts down

## Browser Testing (while MSFS is running)

- Status: `http://127.0.0.1:7117/health`
- Airport exits: `http://127.0.0.1:7117/api/airport?icao=EDDF`

If the bridge is not running, the BB711 EFB App automatically falls back to the BB711 database or `FacilityLoader`.


## Verification (SHA-256 Checksums) – Both files are available on the BB711 Discord

To verify the integrity of the downloaded files, you can compare their SHA-256 hashes against the checksums officially published on the BB711 Discord.

* **File:** `BB711SimConnectBridge.zip`
* **SHA-256:** `B2251722DB21402BA533274866E23FF1904E285FE1E55AD3F1A8B312208B2591`

- **File:** `bb711-efb-app.zip`
- **SHA-256:** `68DE42070AFB518489F7CE8995ED53354A80E3994C1ACFB441892F9191C1348C`

To verify the files using Windows PowerShell:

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
cd BB711SimConnectBridge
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
* **SHA-256:** `B2251722DB21402BA533274866E23FF1904E285FE1E55AD3F1A8B312208B2591`

- **Datei:** `bb711-efb-app.zip`
- **SHA-256:** `68DE42070AFB518489F7CE8995ED53354A80E3994C1ACFB441892F9191C1348C`

Überprüfung in der Windows PowerShell:

```powershell
Get-FileHash .\BB711SimConnectBridge.zip -Algorithm SHA256
```

```powershell
Get-FileHash .\bb711-efb-app.zip -Algorithm SHA256
```
