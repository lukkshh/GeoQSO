# GeoQSO

GeoQSO is a Windows amateur radio logbook with offline callsign lookup and an interactive world map.

## Build and run

Install the .NET SDK version pinned in [global.json](global.json). Install the Microsoft Edge WebView2 Evergreen Runtime to use the map. Run these commands from the repository root in PowerShell.

```powershell
dotnet build -c Release
dotnet test -c Release --no-build
dotnet run --project GeoQSO.App -c Release --no-build
```

## Get started

- Open **Settings → My Station** and enter your station coordinates or Maidenhead locator to calculate distance and bearing. You can also change the language and theme in Settings.
- Press **Ctrl+N** to start a contact, **Ctrl+S** to save it, or **Ctrl+F** to search the logbook. Double-click a saved contact to edit it.
- GeoQSO stores the logbook and settings under `%LOCALAPPDATA%\GeoQSO`.

See [third-party notices](THIRD-PARTY-NOTICES.md) for bundled assets and licenses.

## Official branding

The approved GeoQSO assets live in [GeoQSO.App/Assets/Branding](GeoQSO.App/Assets/Branding). The original PNG is the source master, the 1024-pixel PNG provides the title bar and sidebar artwork, and the ten-frame ICO provides the Windows executable and native window icons.

Release and Debug builds produce `GeoQSO.exe`. The runtime artwork is embedded. For portable use, distribute the complete publish folder so that the map and third-party notices are included. A framework-dependent publish requires the .NET 10 Desktop Runtime. Add `-r win-x64 --self-contained true` to publish with the .NET runtime included.

GeoQSO is licensed under the [MIT License](LICENSE). Copyright (c) 2026 Luka Shvelidze.

GeoQSO's map controls and popups follow the application language. OpenStreetMap renders street names into its standard raster tiles. Custom raster layers use the labels supplied by their configured provider and URL. The bundled coastline layer contains no place-name labels. [OpenStreetMap tile policy](https://operations.osmfoundation.org/policies/tiles/)
