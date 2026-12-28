<p align="center">
  <img src="GeoQSO.App/Assets/Branding/GeoQSO-1024.png" alt="GeoQSO logo" width="140">
</p>

<h1 align="center">GeoQSO</h1>

<p align="center">
  <a href="GeoQSO.App/GeoQSO.App.csproj"><img src="https://img.shields.io/badge/version-1.2.0-blue" alt="Application version 1.2.0"></a>
  <a href="GeoQSO.Tests"><img src="https://img.shields.io/badge/tests-121_passing-brightgreen" alt="121 automated tests passing"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue" alt="MIT License"></a>
  <a href="https://dotnet.microsoft.com/download/dotnet/10.0"><img src="https://img.shields.io/badge/.NET-10_LTS-512BD4" alt=".NET 10 LTS"></a>
  <a href="#compatibility"><img src="https://img.shields.io/badge/platform-Windows-0078D4" alt="Windows platform"></a>
  <a href="#contributing"><img src="https://img.shields.io/badge/pull_requests-welcome-brightgreen" alt="Pull requests welcome"></a>
</p>

GeoQSO is a Windows amateur radio logbook with offline callsign lookup and an interactive world map.

GeoQSO is completely free, open source, and ad-free. It requires no registration or activation.

## Features

- Log and edit QSOs with automatic UTC timing, manual timestamps, and Quick Logging for consecutive contacts.
- Search contact history and filter the logbook by callsign, country, band, mode, or date.
- Look up DXCC entities and approximate locations offline. Configure your station location to calculate distance and bearing.
- Explore saved contacts on a world map with clustered markers, great-circle paths, and an offline coastline layer.
- Use the Distance tool on the Dashboard or World Map to measure from your configured station. Use the separate Elevation tool to see estimated terrain elevation in meters above mean sea level at any point, with or without a station profile. Press Escape or click the active tool again to exit.
- Choose a light, dark, or system theme.

## Languages

Georgian (default), English, and Russian.

## Compatibility

| Operating System | Architecture | Status                  |
| ---------------- | ------------ | ----------------------- |
| Windows 11       | x64          | ✅ Tested & Working     |
| Windows 10       | x64          | ⏳ Pending verification |

## System requirements

- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) for framework-dependent builds. The self-contained package below includes it.
- [Microsoft Edge WebView2 Evergreen Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) for the interactive map.

Logging and offline callsign lookup work without internet access. Online map tiles require an internet connection.

Distance measurements work offline. The Elevation tool sends only the selected point’s coordinates to [Open Topo Data](https://www.opentopodata.org/#public-api) and caches successful lookups for the current session. The elevation source is the [Mapzen terrain dataset](https://www.opentopodata.org/datasets/mapzen/).

## Installation

On an x64 Windows PC, publish a portable copy from the repository root using the SDK listed below.

```powershell
dotnet publish .\GeoQSO.App\GeoQSO.App.csproj -c Release -r win-x64 --self-contained true -o .\artifacts\GeoQSO-win-x64
```

Keep the publish folder intact and launch `GeoQSO.exe` from it. GeoQSO stores your logbook and settings in `%LOCALAPPDATA%\GeoQSO`.

## Build from source

Install the [.NET SDK](https://dotnet.microsoft.com/download/dotnet/10.0) version pinned in [global.json](global.json), then run these commands from the repository root in PowerShell.

```powershell
dotnet build -c Release
dotnet run --project .\GeoQSO.App\GeoQSO.App.csproj -c Release --no-build
```

## Contributing

Open a GitHub issue to report a bug or propose a change. Include your GeoQSO version, Windows version, and steps to reproduce bugs. Pull requests are welcome. Run `dotnet test` before submitting code changes.

The latest verified run for version 1.2.0 passed 116 .NET tests and 5 solar tests.

## Acknowledgements

GeoQSO uses Big CTY by Jim Reisert (AD1C), Country Flags by hampusborgos, Unicode CLDR, Leaflet, Leaflet.markercluster, and Natural Earth. See the [third-party notices](THIRD-PARTY-NOTICES.md) for licenses and credits.

The default online map uses tiles from [© OpenStreetMap contributors](https://www.openstreetmap.org/copyright) under the [OpenStreetMap tile usage policy](https://operations.osmfoundation.org/policies/tiles/).

## License

GeoQSO is licensed under the [MIT License](LICENSE).
Copyright (c) 2026 Luka Shvelidze.
