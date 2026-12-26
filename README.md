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
