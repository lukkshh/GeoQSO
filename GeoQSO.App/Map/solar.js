"use strict";

const solarRadians = Math.PI / 180;
const solarDegrees = 1 / solarRadians;
const solarSin = angle => Math.sin(angle * solarRadians);
const solarCos = angle => Math.cos(angle * solarRadians);
const solarModulo = (value, period) => ((value % period) + period) % period;

// NOAA GML Solar Calculator, based on Meeus, Astronomical Algorithms.
// https://gml.noaa.gov/grad/solcalc/calcdetails.html
function solarPosition(utc) {
    const julianDay = utc / 86400000 + 2440587.5;
    const t = (julianDay - 2451545) / 36525;
    const meanLongitude = solarModulo(280.46646 + t * (36000.76983 + t * 0.0003032), 360);
    const anomaly = 357.52911 + t * (35999.05029 - 0.0001537 * t);
    const eccentricity = 0.016708634 - t * (0.000042037 + 0.0000001267 * t);
    const center = solarSin(anomaly) * (1.914602 - t * (0.004817 + 0.000014 * t))
        + solarSin(2 * anomaly) * (0.019993 - 0.000101 * t) + solarSin(3 * anomaly) * 0.000289;
    const omega = 125.04 - 1934.136 * t;
    const apparentLongitude = meanLongitude + center - 0.00569 - 0.00478 * solarSin(omega);
    const obliquity = 23 + (26 + (21.448 - t * (46.815 + t * (0.00059 - 0.001813 * t))) / 60) / 60
        + 0.00256 * solarCos(omega);
    const y = Math.tan(obliquity * solarRadians / 2) ** 2;
    const equationOfTime = 4 * solarDegrees * (y * solarSin(2 * meanLongitude)
        - 2 * eccentricity * solarSin(anomaly)
        + 4 * eccentricity * y * solarSin(anomaly) * solarCos(2 * meanLongitude)
        - y * y * solarSin(4 * meanLongitude) / 2
        - 1.25 * eccentricity * eccentricity * solarSin(2 * anomaly));
    const minutes = solarModulo(utc, 86400000) / 60000;
    return {
        declination: Math.asin(solarSin(obliquity) * solarSin(apparentLongitude)) * solarDegrees,
        longitude: solarModulo(360 - (minutes + equationOfTime) / 4, 360) - 180
    };
}

// At a fixed latitude, sin(elevation) = offset - amplitude * cos(anti-solar hour angle).
// Solve the threshold along that parallel and return the visible spans in unwrapped longitude.
function solarShadowSpans(position, latitude, elevationSine, west, east) {
    const offset = solarSin(latitude) * solarSin(position.declination);
    const amplitude = solarCos(latitude) * solarCos(position.declination);
    if (offset + amplitude <= elevationSine) return [[west, east]];
    if (offset - amplitude >= elevationSine) return [];

    const halfWidth = Math.acos((offset - elevationSine) / amplitude) * solarDegrees;
    const start = position.longitude + 180 - halfWidth;
    const spans = [];
    for (let left = start + 360 * Math.floor((west - start) / 360); left < east; left += 360) {
        const right = left + 2 * halfWidth;
        if (right > west) spans.push([Math.max(left, west), Math.min(right, east)]);
    }
    return spans;
}
