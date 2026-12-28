"use strict";

class Grayline extends L.Layer {
    onAdd(map) {
        this.canvas = L.DomUtil.create("canvas", "leaflet-zoom-hide", map.getPane("graylinePane"));
        this.canvas.setAttribute("aria-hidden", "true");
        this.context = this.canvas.getContext("2d");
        this.refreshSun();
        this.timer = setInterval(() => this.refreshSun(), 10000);
    }

    onRemove() {
        clearInterval(this.timer);
        L.DomUtil.remove(this.canvas);
        this.canvas = this.context = null;
    }

    getEvents() {
        return { move: this.draw, zoom: this.draw, resize: this.draw, viewreset: this.draw };
    }

    refreshSun() {
        this.position = solarPosition(Date.now());
        this.draw();
    }

    draw() {
        if (!this.context || !this._map) return;
        const map = this._map;
        const size = map.getSize();
        if (size.x <= 0 || size.y <= 0) return;
        const scale = window.devicePixelRatio || 1;
        const width = Math.round(size.x * scale);
        const height = Math.round(size.y * scale);
        const canvas = this.canvas;
        if (canvas.width !== width || canvas.height !== height) {
            canvas.width = width;
            canvas.height = height;
            canvas.style.width = size.x + "px";
            canvas.style.height = size.y + "px";
        }
        L.DomUtil.setPosition(canvas, map.containerPointToLayerPoint([0, 0]));
        const context = this.context;
        context.clearRect(0, 0, width, height);

        const pixels = map.getPixelBounds();
        const world = map.getPixelWorldBounds();
        const west = map.unproject(pixels.min).lng;
        const east = map.unproject(pixels.max).lng;
        const columnsPerDegree = width / (east - west);
        const rowsPerPixel = height / size.y;
        const top = Math.max(0, Math.ceil((world.min.y - pixels.min.y) * rowsPerPixel));
        const bottom = Math.min(height, Math.floor((world.max.y - pixels.min.y) * rowsPerPixel));
        const twilight = new Path2D();
        const night = new Path2D();
        const civilThreshold = solarSin(-6);
        for (let row = top; row < bottom; row++) {
            const latitude = map.unproject([0, pixels.min.y + (row + 0.5) / rowsPerPixel]).lat;
            for (const [left, right] of solarShadowSpans(this.position, latitude, 0, west, east)) {
                twilight.rect((left - west) * columnsPerDegree, row, (right - left) * columnsPerDegree, 1);
            }
            for (const [left, right] of solarShadowSpans(this.position, latitude, civilThreshold, west, east)) {
                night.rect((left - west) * columnsPerDegree, row, (right - left) * columnsPerDegree, 1);
            }
        }
        const dark = document.body.classList.contains("dark");
        context.fillStyle = dark ? "rgba(125, 153, 197, 0.20)" : "rgba(91, 117, 163, 0.18)";
        context.fill(twilight);
        context.fillStyle = dark ? "rgba(3, 9, 27, 0.43)" : "rgba(19, 29, 62, 0.25)";
        context.fill(night);
    }
}
