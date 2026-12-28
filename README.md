<p align="center">
  <img src="GeoQSO.App/Assets/Branding/GeoQSO-1024.png" alt="GeoQSO logo" width="140">
</p>

<h1 align="center">GeoQSO</h1>

GeoQSO is a Windows amateur radio logbook with offline callsign lookup and an interactive world map.

## Features

- Log and edit QSOs with automatic UTC timing, manual timestamps, and Quick Logging for consecutive contacts.
- Search contact history and filter the logbook by callsign, country, band, mode, or date.
- Look up DXCC entities and approximate locations offline. Configure your station location to calculate distance and bearing.
- Explore saved contacts on a world map with clustered markers, great-circle paths, and an offline coastline layer.
- Choose a light, dark, or system theme.

## Languages

Georgian (default), English, and Russian.

## System requirements

- Windows 10 version 2004 (build 19041) or later, or Windows 11.
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) for framework-dependent builds. The self-contained package below includes it.
- [Microsoft Edge WebView2 Evergreen Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) for the interactive map.

Logging and offline callsign lookup work without internet access. Online map tiles require an internet connection.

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

## Acknowledgements

GeoQSO uses Big CTY by Jim Reisert (AD1C), Country Flags by hampusborgos, Unicode CLDR, Leaflet, Leaflet.markercluster, and Natural Earth. See the [third-party notices](THIRD-PARTY-NOTICES.md) for licenses and credits.

The default online map uses tiles from [© OpenStreetMap contributors](https://www.openstreetmap.org/copyright) under the [OpenStreetMap tile usage policy](https://operations.osmfoundation.org/policies/tiles/).

## License

GeoQSO is licensed under the [MIT License](LICENSE).
Copyright (c) 2026 Luka Shvelidze.
