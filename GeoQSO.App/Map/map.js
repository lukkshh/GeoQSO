"use strict";
const bridge = window.chrome.webview;
const post = message => bridge.postMessage(message);
const map = L.map("map", { zoomControl: false, attributionControl: true, minZoom: 1, maxZoom: 19,
    zoomAnimation: false, fadeAnimation: false, markerZoomAnimation: false, worldCopyJump: false });
map.setView([19, 0], 2);
map.attributionControl.setPrefix(false);
const coastlinePane = map.createPane("coastlinePane");
coastlinePane.style.zIndex = "190";
coastlinePane.style.pointerEvents = "none";
map.createPane("graylinePane");
const grayline = new Grayline();
window.addEventListener("pagehide", () => grayline.remove());
let options = {}, labels = {}, language = "ka-GE", dark = false, picking = false;
let tiles, land, tileLayerKey = "", tileErrorCount = 0, previousViewport = "", firstViewport = true;
let resizing = false, resizeFrame = 0, stableCenter = map.getCenter();
let own, live, selected, picker, liveLine, selectedLine, activePopup;
let selectedId = null, selectionEpoch = -1;
let measuring = false, measurementEpoch = -1, measurementPin, measurementLine;
let elevationPin, elevationPopup, elevationAttributed = false;
let liveData, selectedData, ownData, paths = {}, generation = 0, queued = [], queuedFrame = 0;
const markers = new Map();
const locations = new Map();
const simple = L.layerGroup();
const clustered = L.markerClusterGroup({
    animate: false, showCoverageOnHover: false, spiderfyOnMaxZoom: true, removeOutsideVisibleBounds: true,
    iconCreateFunction: group => L.divIcon({className:"", iconSize:[32,32],
        html: '<span class="cluster">' + group.getChildCount() + '</span>'})
});
let groups = clustered.addTo(map);
const localAttribution = '<a href="#naturalEarth" data-link="naturalEarth">Natural Earth</a>';
const osmAttribution = '&copy; <a href="#osm" data-link="osm">OpenStreetMap contributors</a>';
const elevationAttribution = '<a href="#elevation" data-link="elevation">Open Topo Data / Mapzen</a>';
const point = p => [Math.max(-85,Math.min(85,p.latitude)), p.longitude];
const wrapPoint = p => ({ latitude:p.lat, longitude:((p.lng + 180) % 360 + 360) % 360 - 180 });
const text = key => labels[key] || "";
const styleLand = () => {
    const style = getComputedStyle(document.body);
    return {color: style.getPropertyValue("--shore").trim(), fillColor: style.getPropertyValue("--land").trim(),
        weight: 1, fillOpacity: 1, interactive: false};
};
fetch("vendor/land.geojson").then(response => response.json()).then(data => {
    land = L.layerGroup([-360,0,360].map(offset => L.geoJSON(data, {
        pane:"coastlinePane", style:styleLand,
        coordsToLatLng:coords => L.latLng(coords[1],coords[0]+offset)
    }))).addTo(map);
}).catch(() => {});
map.attributionControl.addAttribution(localAttribution);
document.addEventListener("click", event => {
    const link = event.target.closest("[data-link]");
    if (link) { event.preventDefault(); post({kind:"link", link:link.dataset.link}); }
});
const escapeHtml = value => String(value).replace(/[&<>"']/g, c => ({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"})[c]);

function applyTiles(force = false) {
    const choice = options.layer === "Auto" ? "Osm" : options.layer;
    const url = choice === "Osm" ? "https://tile.openstreetmap.org/{z}/{x}/{y}.png" :
        choice === "Custom" ? options.customTileUrl : "";
    const key = url + (choice === "Custom" ? options.customAttribution : "");
    if (!force && tileLayerKey === key) return;
    tileLayerKey = key;
    if (tiles) {tiles.remove(); tiles = null;}
    tileErrorCount = 0;
    post({kind:"tilesAvailable"});
    if (!url) return;
    tiles = L.tileLayer(url, {
        attribution: choice === "Osm" ? osmAttribution : escapeHtml(options.customAttribution || ""),
        minZoom: 1, maxZoom: 19, maxNativeZoom: 19, updateWhenIdle: true, keepBuffer: 0,
        referrerPolicy: "strict-origin-when-cross-origin"
    });
    tiles.on("tileerror", () => { if (++tileErrorCount === 1) post({kind:"tilesUnavailable"}); });
    tiles.on("loading", () => { tileErrorCount = 0; });
    tiles.on("load", () => { if (tileErrorCount === 0) post({kind:"tilesAvailable"}); });
    tiles.addTo(map);
}
function formatNumber(number, digits = 1) {
    return new Intl.NumberFormat(language, {maximumFractionDigits:digits}).format(number);
}
function icon(kind, approximate = false) {
    const sign = kind === "own" ? "+" : kind === "pick" ? "+" : kind === "selected" ? "●" : "";
    return L.divIcon({className:"", iconSize:[22,22], iconAnchor:[11,11], popupAnchor:[0,-11],
        html:'<span class="station '+ kind + (approximate ? ' approximate' : '') +'">'+sign+'</span>'});
}
function popupOptions() {
    const size = map.getSize();
    const maxWidth = Math.max(90, Math.min(255, size.x - 48));
    return {autoPan:false,minWidth:Math.min(160,maxWidth),maxWidth,maxHeight:Math.max(32,Math.min(185,size.y-64))};
}
function positionMapPopup(popup) {
    const element = popup?.getElement();
    if (!element) return;
    element.style.translate = "";
    const size = map.getSize(), anchor = map.latLngToContainerPoint(popup.getLatLng());
    if (anchor.x < 0 || anchor.x > size.x || anchor.y < 0 || anchor.y > size.y) return;
    const bounds = element.getBoundingClientRect(), view = map.getContainer().getBoundingClientRect();
    const dx = Math.min(view.right - 5 - bounds.right, Math.max(0, view.left + 5 - bounds.left));
    const dy = Math.min(view.bottom - 5 - bounds.bottom, Math.max(0, view.top + 5 - bounds.top));
    element.style.translate = `${dx}px ${dy}px`;
}
function refreshPopup(updateContent = true) {
    const element = activePopup?.getElement();
    if (!element) return;
    if (updateContent) {
        const content = element.querySelector(".leaflet-popup-content");
        const scroll = content.scrollTop;
        Object.assign(activePopup.options, popupOptions());
        activePopup.update();
        content.scrollTop = scroll;
    }
    const close = element.querySelector(".leaflet-popup-close-button");
    if (close) {
        close.title = text("Close");
        close.setAttribute("aria-label",text("Close"));
    }
    positionMapPopup(activePopup);
}
function applyLocalization(state) {
    labels = state.labels;
    language = state.language;
    document.documentElement.lang = language;
    map.getContainer().setAttribute("aria-label", text("WorldMap"));
    document.getElementById("picker-help").textContent = text("MapPickHelp");
    for (const [layer, caption] of [[own, ownData?.callsign || text("MyStation")], [picker, text("StationLocation")]]) {
        if (!layer) continue;
        layer.options.title = layer.options.alt = caption;
        const element = layer.getElement();
        if (element) { element.title = caption; element.setAttribute("aria-label", caption); }
    }
    refreshPopup();
}
function popup(marker, historic) {
    const root = document.createElement("div"), title = document.createElement("div");
    title.className = "popup-title";
    if (/^[a-z][a-z-]{1,5}$/.test(marker.flag)) {
        const flag = document.createElement("img");
        flag.src = "flags/" + marker.flag + ".png"; flag.alt = "";
        title.append(flag);
    }
    title.append(document.createTextNode(marker.callsign || text("MyStation")));
    root.append(title);
    const row = (key, value) => {
        if (value === null || value === undefined || value === "") return;
        const div = document.createElement("div"), name = document.createElement("b");
        div.className = "popup-row";
        name.textContent = text(key) + " · ";
        div.append(name, document.createTextNode(String(value))); root.append(div);
    };
    row("Country", marker.country);
    row("OperatorName", marker.operator);
    row("Qth", marker.qth);
    row("Dxcc", marker.dxcc);
    row("CqZone", marker.cqZone);
    row("ItuZone", marker.ituZone);
    row("Grid", marker.grid);
    row("Transceiver", marker.transceiver);
    row("Antenna", marker.antenna);
    row("MapCoordinates", formatNumber(marker.point.latitude,5) + ", " + formatNumber(marker.point.longitude,5));
    if (marker.source) row("LocationSource", text(marker.source));
    if (marker.accuracy) row("MapAccuracy", text(marker.accuracy));
    if (marker.distance !== null) row("PathDistance",
        formatNumber(options.miles ? marker.distance / 1.609344 : marker.distance, 0) +" "+text(options.miles ? "MilesSymbol":"KilometersSymbol"));
    if (marker.bearing !== null) row("BearingShort", Math.round(marker.bearing)%360+"° "+
        text("Direction"+(Math.floor((marker.bearing+22.5)/45)%8)));
    if (marker.frequencyMode) row("Frequency", marker.frequencyMode);
    if (historic && marker.id > 0) {
        const button = document.createElement("button"); button.type="button"; button.className="popup-button";
        button.textContent=text("Edit"); button.addEventListener("click",()=>post({kind:"open",id:marker.id}));
        root.append(button);
    }
    return root;
}
function near(p, reference) {
    return [point(p)[0], p.longitude + Math.round((reference - p.longitude)/360)*360];
}
function markerReference() {
    return ownData?.point.longitude ?? map.getCenter().lng;
}
function updateMarker(layer, data, kind, historical) {
    if (!data || picking) {
        if (layer) layer.remove();
        return null;
    }
    const position = near(data.point, markerReference());
    const title = data.callsign || text("MyStation");
    const approximate = data.accuracy === "EntityLevel";
    if (!layer) {
        layer = L.marker(position, {
            icon:icon(kind,approximate), title, alt:title, zIndexOffset:kind==="selected"?900:500
        }).bindPopup(()=>popup(layer.geoData,layer.geoHistorical),popupOptions()).addTo(map);
        layer.geoApproximate = approximate;
    } else {
        if (!layer.getLatLng().equals(position)) layer.setLatLng(position);
        if (layer.geoApproximate !== approximate) {
            layer.geoApproximate = approximate;
            layer.setIcon(icon(kind,approximate));
        }
        const element = layer.getElement();
        if (element) { element.title=title; element.setAttribute("aria-label",title); }
    }
    layer.geoData = data;
    layer.geoHistorical = historical;
    if (layer.isPopupOpen()) refreshPopup();
    return layer;
}
function addOutlinedPath(coordinates, dashArray) {
    const stroke = { dashArray, lineCap:"round", interactive:false };
    return L.layerGroup([
        L.polyline(coordinates, { ...stroke, color:"#181818", weight:5.5 }),
        L.polyline(coordinates, { ...stroke, color:"#fff", weight:2.5 })
    ]).addTo(map);
}
function updatePath(layer, marker, coordinates, dashArray) {
    if (layer) layer.remove();
    if (!options.showLines || picking || !marker || !coordinates || coordinates.length < 2) return null;
    const shift = Math.round((markerReference()-coordinates[0].longitude)/360)*360;
    return addOutlinedPath(coordinates.map(p=>[point(p)[0],p.longitude+shift]), dashArray);
}
function reportFeatures() {
    post({kind:"features",count:(own?1:0)|(live?2:0)|(selected?4:0)|(liveLine||selectedLine?8:0)});
}
function refreshSingles(state) {
    const changedLive = JSON.stringify(liveData?.point) !== JSON.stringify(state.live?.point) ||
        JSON.stringify(ownData?.point) !== JSON.stringify(state.own?.point);
    ownData=state.own; liveData=state.live; paths.live=state.path;
    own=updateMarker(own,ownData,"own",false);
    live=updateMarker(live,options.contacts!=="Selected"?liveData:null,"live",liveData?.id>0);
    liveLine=updatePath(liveLine,live,paths.live,liveData?.accuracy==="EntityLevel"?"5 5":null);
    reportFeatures();
    if (options.autoCenter && state.allowFit && changedLive) {
        if (liveData) fit([ownData?.point,liveData.point,...(paths.live||[])]);
        else if (ownData) fit([ownData.point]);
    }
}
function isSelectionPopup(popup) {
    return popup && (popup === selected?.getPopup() || popup === markers.get(selectedId)?.layer.getPopup());
}
function refreshSelection(state) {
    const changed = selectedId !== state.id;
    if (changed && isSelectionPopup(activePopup)) map.closePopup(activePopup);
    selectionEpoch = state.selectionEpoch;
    selectedId = state.id;
    selectedData = state.marker;
    paths.selected = state.path;
    selected=updateMarker(selected,options.contacts!=="Current"?selectedData:null,"selected",true);
    selectedLine=updatePath(selectedLine,selected,paths.selected,"7 5");
    reportFeatures();
    if (selected && changed) {
        if (options.autoCenter) fit([state.origin || ownData?.point,selectedData.point,...(paths.selected||[])]);
        selected.openPopup();
    }
}
function selectContact(id) {
    post({kind:"select",id,selectionEpoch});
}
function refreshMeasurement(state) {
    if (state.active && !measuring && activePopup) map.closePopup(activePopup);
    measuring = state.active;
    measurementEpoch = state.measurementEpoch;
    document.body.classList.toggle("measuring", measuring);
    refreshElevation(state);
    if (!state.result) {
        measurementPin?.remove();
        measurementLine?.remove();
        measurementPin = measurementLine = null;
        return;
    }

    const {destination, kilometers, path} = state.result;
    const pin = near(destination, map.getCenter().lng);
    const distance = options.miles ? kilometers / 1.609344 : kilometers;
    const label = document.createElement("span");
    label.textContent = formatNumber(distance, distance < 1 ? 4 : distance < 100 ? 1 : 0) +
        " " + text(options.miles ? "MilesSymbol" : "KilometersSymbol");
    if (measurementPin) {
        measurementPin.setLatLng(pin).setTooltipContent(label);
    } else {
        measurementPin = addMeasurementPin(pin).bindTooltip(label, {
            permanent:true, direction:"top", offset:[0,-7], className:"measure-distance"
        });
    }

    measurementLine?.remove();
    measurementLine = null;
    if (path.length > 1) {
        const shift = Math.round((pin[1] - path.at(-1).longitude) / 360) * 360;
        const copies = shift === 0 ? [0] : [0, shift];
        const coordinates = copies.map(offset => path.map(p => [point(p)[0], p.longitude + offset]));
        measurementLine = addOutlinedPath(coordinates, "8 8");
    }
}
function addMeasurementPin(pin) {
    return L.marker(pin, {
        icon: L.divIcon({className:"measure-pin", iconSize:[12,12], iconAnchor:[6,6]}),
        interactive:false, keyboard:false, zIndexOffset:1000
    }).addTo(map);
}
function refreshElevation(state) {
    const hasElevation = !!state.elevationPoint && Number.isFinite(state.elevationMeters);
    if (hasElevation !== elevationAttributed) {
        if (hasElevation) map.attributionControl.addAttribution(elevationAttribution);
        else map.attributionControl.removeAttribution(elevationAttribution);
        elevationAttributed = hasElevation;
    }
    if (!state.elevationPoint) {
        elevationPopup?.remove();
        elevationPin?.remove();
        elevationPopup = elevationPin = null;
        return;
    }

    const pin = near(state.elevationPoint, map.getCenter().lng);
    const elevation = document.createElement("span");
    elevation.textContent = hasElevation
        ? text("MapElevation") + " · " + formatNumber(state.elevationMeters, 0) + " " + text("MetersSymbol")
        : text(state.elevationLoading ? "MapElevationLoading" : "MapElevationUnavailable");
    if (elevationPin) {
        elevationPin.setLatLng(pin);
        elevationPopup.setLatLng(pin).setContent(elevation);
    } else {
        elevationPin = addMeasurementPin(pin);
        elevationPopup = L.popup({
            className:"measure-elevation", closeButton:false, closeOnClick:false, closeOnEscapeKey:false,
            autoPan:false, interactive:false, offset:[0,-7], minWidth:0, maxWidth:220
        }).setLatLng(pin).setContent(elevation);
        elevationPopup.addTo(map);
    }
    positionMapPopup(elevationPopup);
}
map.on("popupopen", event => {
    if (event.popup === elevationPopup) return;
    activePopup = event.popup;
    refreshPopup(false);
});
map.on("popupclose", event => { if (activePopup === event.popup) activePopup = null; });
map.on("moveend zoomend", () => {
    positionMapPopup(activePopup);
    positionMapPopup(elevationPopup);
});
document.addEventListener("keydown", event => {
    if (event.key !== "Escape" || event.altKey || event.ctrlKey || event.shiftKey || event.metaKey ||
        event.isComposing) return;
    const unrelatedPopup = activePopup && !isSelectionPopup(activePopup);
    if (activePopup) map.closePopup(activePopup);
    if (!event.repeat) {
        if (measuring) post({kind:"stopMeasurement",measurementEpoch});
        else if (!unrelatedPopup) post({kind:"escapeSelection",selectionEpoch});
    }
    event.preventDefault();
    event.stopPropagation();
}, true);
function fit(points) {
    const valid = points.filter(Boolean); if (!valid.length) return;
    const longitudes=valid.map(p=>((p.longitude%360)+360)%360).sort((a,b)=>a-b);
    let gap=-1,start=0;
    for(let i=0;i<longitudes.length;i++){
        const next=longitudes[(i+1)%longitudes.length]+(i===longitudes.length-1?360:0);
        if(next-longitudes[i]>gap){gap=next-longitudes[i];start=next%360;}
    }
    const base=start>180?start-360:start;
    const shifted=valid.map(p=>[point(p)[0], base+((p.longitude-start)%360+360)%360]);
    map.fitBounds(shifted,{padding:[34,34],maxZoom:10,animate:false});
}
function clearHist(version) {
    generation=version; queued=[];
    if(queuedFrame) cancelAnimationFrame(queuedFrame);
    queuedFrame=0;
    markers.clear(); locations.clear(); simple.clearLayers(); clustered.clearLayers();
}
function flushHistory() {
    queuedFrame=0;
    const message=queued.shift(); if(!message) return;
    if(message.version===generation) {
        const layers=[];
        for (const marker of message.markers) {
            const key=marker.point.latitude.toFixed(6)+":"+marker.point.longitude.toFixed(6);
            let group=locations.get(key);
            if(!group){
                group={contacts:[]};
                const first=marker;
                group.layer=L.marker(point(marker.point),{
                    icon:icon("historic",marker.accuracy==="EntityLevel"),title:marker.callsign,alt:marker.callsign
                }).bindPopup(()=>groupPopup(group),popupOptions());
                group.layer.on("click",()=>{if(group.contacts.length===1)selectContact(first.id);});
                locations.set(key,group);
                layers.push(group.layer);
            }
            group.contacts.push(marker);
            markers.set(marker.id,{data:marker,layer:group.layer});
        }
        if(groups===clustered) clustered.addLayers(layers);
        else layers.forEach(layer=>simple.addLayer(layer));
        if(message.last) post({kind:"rendered",count:markers.size});
    }
    if(queued.length) queuedFrame=requestAnimationFrame(flushHistory);
}
function groupPopup(group) {
    if(group.contacts.length===1) return popup(group.contacts[0],true);
    const container=document.createElement("div");
    const heading=document.createElement("strong");
    const list=document.createElement("div");
    const navigation=document.createElement("div");
    const previous=document.createElement("button"), next=document.createElement("button");
    previous.type=next.type="button";
    previous.className=next.className="popup-button";
    previous.textContent=text("Previous"); next.textContent=text("Next");
    const pageSize=10;
    let offset=group.popupOffset || 0;
    function render(){
        heading.textContent=text("MapSameLocation")+" · "+formatNumber(group.contacts.length,0);
        list.replaceChildren();
        for(const marker of group.contacts.slice(offset,offset+pageSize)){
            const item=document.createElement("button");
            item.className="popup-button";
            item.type="button"; item.textContent=marker.callsign;
            item.addEventListener("click",()=>selectContact(marker.id));
            list.append(item,document.createTextNode(" "));
        }
        previous.disabled=offset===0;
        next.disabled=offset+pageSize>=group.contacts.length;
        navigation.hidden=group.contacts.length<=pageSize;
        group.popupOffset=offset;
    }
    previous.addEventListener("click",()=>{offset-=pageSize;render();});
    next.addEventListener("click",()=>{offset+=pageSize;render();});
    navigation.append(previous,next);
    container.append(heading,list,navigation);render();
    return container;
}
function setCluster(value) {
    const next=value?clustered:simple;
    if(next===groups) return;
    groups.remove(); groups.clearLayers(); groups=next.addTo(map);
    const layers=Array.from(locations.values(),group=>group.layer);
    if(groups===clustered) clustered.addLayers(layers);
    else layers.forEach(layer=>simple.addLayer(layer));
}
function showPicker(active, coord) {
    picking=active;
    document.body.classList.toggle("picking",active);
    const help=document.getElementById("picker-help"); help.hidden=!active; help.textContent=text("MapPickHelp");
    if (active && picker && coord && picker.getLatLng().equals(near(coord,map.getCenter().lng))) return;
    if(picker){picker.remove();picker=null;}
    if(active && coord) {
        picker=L.marker(near(coord,map.getCenter().lng),{icon:icon("pick"),draggable:true,
            title:text("StationLocation"),alt:text("StationLocation"),zIndexOffset:1000}).addTo(map);
        picker.on("dragend",()=>post({kind:"pick",...wrapPoint(picker.getLatLng())}));
    }
}
map.on("click", event=>{
    if (picking) post({kind:"pick",...wrapPoint(event.latlng)});
    else if (measuring) post({kind:"measure",measurementEpoch,...wrapPoint(event.latlng)});
});
map.on("moveend zoomend",()=>{
    if (resizing || map.getContainer().clientWidth < 100 || map.getContainer().clientHeight < 70) return;
    stableCenter=map.getCenter();
    const c=wrapPoint(stableCenter);
    const key=JSON.stringify([c.latitude,c.longitude,map.getZoom()]);
    if(previousViewport!==key){previousViewport=key;post({kind:"viewport",...c,zoom:map.getZoom()});}
});
function resizeMap() {
    if(resizeFrame) cancelAnimationFrame(resizeFrame);
    resizeFrame=requestAnimationFrame(()=>{
        const host=map.getContainer();
        if(host.clientWidth<100 || host.clientHeight<70) return;
        const zoom=map.getZoom();
        resizing=true;
        map.invalidateSize({pan:false,animate:false});
        map.setView(stableCenter,zoom,{animate:false,reset:true});
        resizing=false;
        refreshPopup();
    });
}
window.addEventListener("resize",resizeMap);
bridge.addEventListener("message", ({data:m})=>{
    switch(m.kind){
    case "localization": applyLocalization(m); break;
    case "grayline":
        if (m.enabled) grayline.addTo(map);
        else grayline.remove();
        break;
    case "configuration":
        options=m.options; dark=m.dark;
        document.body.classList.toggle("dark",dark);
        if (map.hasLayer(grayline)) grayline.draw();
        if(land) land.eachLayer(layer=>layer.setStyle(styleLand()));
        applyTiles(); setCluster(options.cluster);
        if(firstViewport && options.center){
            firstViewport=false;map.setView(point(options.center),options.zoom,{animate:false});
        } else firstViewport=false;
        requestAnimationFrame(()=>requestAnimationFrame(()=>post({kind:"appearance",count:dark?1:0})));
        break;
    case "state": refreshSingles(m); break;
    case "selection": refreshSelection(m); break;
    case "measurement": refreshMeasurement(m); break;
    case "reset": clearHist(m.version); break;
    case "markers":
        if(m.version===generation){queued.push(m);if(!queuedFrame) queuedFrame=requestAnimationFrame(flushHistory);}
        break;
    case "picker": showPicker(m.active,m.point);break;
    case "command":
        if(m.action==="plus") map.zoomIn();
        if(m.action==="minus") map.zoomOut();
        if(m.action==="fitPair") fit([ownData?.point,liveData?.point||selectedData?.point,
            ...(liveData ? paths.live||[] : paths.selected||[])]);
        if(m.action==="center" && ownData) map.panTo(near(ownData.point,map.getCenter().lng),{animate:false});
        if(m.action==="fitVisible") fit([ownData?.point,liveData?.point,selectedData?.point,
            ...Array.from(markers.values(),marker=>marker.data.point)]);
        if(m.action==="retry") applyTiles(true);
        if(m.action==="resize") resizeMap();
        break;
    }
});
post({kind:"ready"});
