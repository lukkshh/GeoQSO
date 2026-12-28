# Third-party data

- **Big CTY, 2026-09-06**, Amateur Radio Country Files by Jim Reisert, AD1C. The bundled CSV supplies callsign prefix and exact exceptions, numeric DXCC codes, zones and approximate coordinates. The redistribution notice is included in `GeoQSO.Infrastructure/Data/CTY-LICENSE.txt`. [Upstream release](https://www.country-files.com/bigcty/download/2026/bigcty-20260906.zip)
- **Country Flags 1.2.10**, hampusborgos/country-flags. The bundled PNGs are upstream renders of national and territorial flag designs. The upstream README identifies the flag designs as public domain. [Project and asset notice](https://github.com/hampusborgos/country-flags)
- **Unicode CLDR 48.2**, Unicode, Inc. The Georgian and Russian display names in the entity metadata table are derived from CLDR territory names. The license is included in `GeoQSO.Infrastructure/Data/CLDR-LICENSE.txt`. [Upstream release](https://github.com/unicode-org/cldr-json/tree/48.2.0)

DXCC identity is stored independently of flag territory codes. Some separate DXCC entities display the administering country's flag when a distinct flag is unavailable. Entities without a suitable flag have no flag shown.

## Map assets and services

- **Leaflet 1.9.4** is bundled locally under the BSD 2-Clause license. See `GeoQSO.App/Map/vendor/Leaflet-LICENSE.txt` and the [upstream release](https://leafletjs.com/download).
- **Leaflet.markercluster 1.5.3** is bundled locally under the MIT license. See `GeoQSO.App/Map/vendor/MarkerCluster-LICENSE.txt` and the [upstream source](https://github.com/Leaflet/Leaflet.markercluster/tree/v1.5.3).
- **Natural Earth 5.1.2**, public-domain 1:110m land data. See `GeoQSO.App/Map/vendor/NaturalEarth-NOTICE.txt` and the [terms of use](https://www.naturalearthdata.com/about/terms-of-use/).
- **OpenStreetMap** tiles are retrieved on demand with in-map contributor attribution. See the [tile usage policy](https://operations.osmfoundation.org/policies/tiles/) and [copyright and attribution](https://www.openstreetmap.org/copyright). Other configured providers have their own terms.
- **Open Topo Data** supplies on-demand elevation from **Mapzen Terrain Tiles v1.1**. The map credits both providers when it displays an elevation. See the [public API limits](https://www.opentopodata.org/#public-api), [Mapzen dataset](https://www.opentopodata.org/datasets/mapzen/), and [underlying data credits](https://github.com/tilezen/joerd/blob/master/docs/attribution.md).
- **Microsoft Edge WebView2** uses Microsoft.Web.WebView2 1.0.4443.33. The application uses the separately installed [Evergreen Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).
