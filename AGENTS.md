# GeoQSO project conventions

- Use the pinned .NET 10 SDK and PowerShell-compatible commands. The WPF app targets net10.0-windows. Keep Core independent of WPF and persistence.
- Verify stable NuGet versions before adding them. Keep UI logic in MVVM view models and use dependency injection for infrastructure.
- Store user data under LocalApplicationData/GeoQSO. Evolve the database with migrations. Protect credentials with Windows-protected storage and keep them out of logs and source control.
- Store QSO timestamps in UTC. Validate inputs and use resource keys for UI text.
- Use official integration documentation. Preserve offline operation, tile attribution and read-only CAT control.
- Build and test each phase. Record completed and pending work in PLAN.md and expose only working features.

## QSO workflow and localization

- Capture automatic start once per contact and the automatic end when saving. Keep historical and manually entered UTC timestamps. Calculate durations across date boundaries.
- Ctrl+N starts a contact, Ctrl+S saves, Ctrl+F focuses logbook search and Escape cancels the editor with confirmation when changes exist.
- Quick Logging prepares the next draft after saving. The clock starts on New QSO or the first nonblank callsign entry.
- Keep matching resource keys for ka-GE, en-US and ru-RU. Georgian is the default. Persist language, quick logging, local-time display, digital report defaults and last-used rig values under the application data directory.
- Callsign history uses debounced SQLite queries. Offline country, DXCC, flag and geographic resolution use the bundled CTY dataset. Interactive map updates remain Phase 4.

## Station and callsign data

- Preserve older SQLite records with additive migrations. Store personal station preferences separately from the historical QSO location snapshot.
- Accept either dot or comma as a decimal separator for frequency and coordinates. Keep UTC and persistence values culture-independent.
- Keep offline lookup and logging functional without a station profile, credentials or network access. Distinguish entity approximations, Maidenhead, directory locations and manually entered coordinates.
- Run desktop CRUD regression tests against isolated profiles in all supported languages. Keep external credentials in current-user Windows-protected storage and out of logs.
- Desktop automation sets GEOQSO_PROFILE_DIRECTORY only for isolated test runs. The normal profile stays under LocalApplicationData/GeoQSO.

## Search and themes

- Reuse the same SQLite search service and filters across Dashboard and Logbook. Search and palette changes must preserve the active draft, UTC timer, current filters and selected contact.
- Classic neutral black-and-white palettes supersede blue-gray design targets. Prefer native WPF UI control templates and centralized DynamicResource brushes. Reserve chromatic colors for semantic indicators, flags and future map markers.
- Keep runtime Light, Dark and System preferences and verify both visible themes on the Windows desktop.

## World map

- Keep a single WebView2 instance across the Dashboard and World Map. Use the Windows 10 2004 API target for the WebView2 composition control and retain .NET 10.
- Bundle and version pin Leaflet, marker clustering, and licensed coastline data. Fetch visible tiles only, respect provider policies and include attribution. The low-detail coastline layer is not a street-level offline basemap.
- Use origin-checked structured JSON, allowlisted resource requests and text-only popup rendering. Keep database access and credentials outside WebView2.
- Preserve active drafts and viewport during theme and search changes. Treat saved geographic snapshots as historical records and never reconstruct absent station origins. Save picker changes only after explicit confirmation.
- Use temporary profiles for all desktop tests and synthetic scale checks. Stop before Phase 5 until the user approves it.

## Desktop layout conventions

- Keep the title bar focused on branding, navigation and window controls. Theme selection belongs in Settings.
- Keep main-window caption and resize hit testing in WPF WindowChrome. Keep the native system menu and window styles enabled, and mark only interactive title bar controls as client input.
- Keep confirmation dialogs compact and content-sized. The station country dropdown must preserve existing profile text and allow custom entries.
- Keep the header and status visible. Provide independent scrolling for editor, settings, sidebar, dialogs and virtualized grids.
- Fit restored window bounds to the current monitor work area. Keep profile layout preferences independent of SQLite contact records.
- Preserve the active draft, timer, selection and map controller across sidebar and compact-layout changes. Avoid passing zero dimensions to WebView2 composition.

## Official branding

- Keep the approved artwork in `GeoQSO.App/Assets/Branding`. Preserve all three supplied files byte for byte, including their transparency.
- Use `GeoQSO-1024.png` for in-app branding and `GeoQSO.ico` for the executable and native window icon. Embed both through relative project paths and WPF resources. Keep `GeoQSO-Original.png` as source artwork.
- Use the same artwork in both neutral themes. Verify shell icons and both sidebar states when changing branding or packaging.

## Operational UI

- Keep the sidebar focused on the operational tabs. Add About in Phase 8 before public release. Keep copyright and licensing in the repository.
- Keep the Quick Logging tooltip aligned with the saved-draft workflow and localize it in Georgian, English and Russian.

## Runtime localization and dialogs

- Use the observable localization binding for DataGrid column headers and detached navigation or menu content. Keep the same controls, selection and viewport when switching languages.
- Send WebView2 localization independently of map configuration. Translate GeoQSO overlays and popup controls and preserve provider-rendered raster labels and required attribution.
- Use owned, work-area-clamped dialogs and the neutral theme resources. Keep the non-destructive action as the keyboard default for confirmations that delete or discard data.
- Close clean sessions without prompting. For active or unsaved QSOs, offer Save and Exit, Exit Without Saving and Cancel. Keep the draft open when validation or the database save fails.
