const assert = require("node:assert/strict");
const { readFileSync } = require("node:fs");
const { join } = require("node:path");
const { runInNewContext } = require("node:vm");
const { test } = require("node:test");

const production = readFileSync(join(__dirname, "../GeoQSO.App/Map/solar.js"), "utf8");
const { solarPosition, solarShadowSpans } = runInNewContext(
    production + "\n({ solarPosition, solarShadowSpans })");
const radians = Math.PI / 180;
const positionAt = time => solarPosition(Date.parse(time));
const spans = (position, latitude, elevation, west, east) =>
    JSON.parse(JSON.stringify(solarShadowSpans(position, latitude, Math.sin(elevation * radians), west, east)));

test("geometric elevation agrees with published SPA benchmarks in Golden, Colorado", () => {
    // https://github.com/pvlib/pvlib-python/blob/main/tests/test_solarposition.py
    for (const [time, expected] of [
        ["2003-10-17T19:30:30Z", 39.872046],
        ["2003-10-18T19:30:30Z", 39.505196]
    ]) {
        const { declination, longitude } = positionAt(time);
        const latitude = 39.742476 * radians;
        const declinationRad = declination * radians;
        const elevation = Math.asin(Math.sin(latitude) * Math.sin(declinationRad)
            + Math.cos(latitude) * Math.cos(declinationRad)
            * Math.cos((-105.1786 - longitude) * radians)) / radians;
        assert.ok(Math.abs(elevation - expected) < 0.02, `${time}: ${elevation}° vs ${expected}°`);
    }
});

test("declination crosses the equator and reaches opposite solstitial extremes", () => {
    for (const [time, expected] of [
        ["2024-03-20T03:06:00Z", 0],
        ["2024-06-20T20:51:00Z", 23.44],
        ["2024-09-22T12:44:00Z", 0],
        ["2024-12-21T09:20:00Z", -23.44]
    ]) {
        assert.ok(Math.abs(positionAt(time).declination - expected) < 0.03, time);
    }
});

test("shadows cross the antimeridian continuously in every visible world copy", () => {
    const sun = { declination: 0, longitude: 0 };
    assert.deepEqual(spans(sun, 0, 0, -180, 540), [[-180, -90], [90, 270], [450, 540]]);
    assert.deepEqual(spans(sun, 0, -6, -180, 180), [[-180, -96], [96, 180]]);
    assert.deepEqual(spans({ ...sun, longitude: 180 }, 0, 0, -180, 180), [[-90, 90]]);
});

test("polar caps and all-day civil twilight produce complete or empty parallels", () => {
    const sun = { declination: 23.44, longitude: 180 };
    assert.deepEqual(spans(sun, 90, 0, -180, 180), []);
    assert.deepEqual(spans(sun, -90, -6, -180, 180), [[-180, 180]]);
    const polarTwilight = { ...sun, declination: 3 };
    assert.deepEqual(spans(polarTwilight, -90, 0, -180, 180), [[-180, 180]]);
    assert.deepEqual(spans(polarTwilight, -90, -6, -180, 180), []);
    assert.deepEqual(spans({ ...sun, declination: -23.44 }, 85, -6, -180, 180), [[-180, 180]]);
});

test("terminator moves west on successive ten-second updates", () => {
    const first = positionAt("2024-03-20T12:00:00Z");
    const second = positionAt("2024-03-20T12:00:10Z");
    assert.ok(Math.abs(first.longitude - second.longitude - 10 / 240) < 0.0001);
});
