"""Regenerate the equirectangular atlases from Natural Earth's public-domain 1:50m land polygons.
Input: https://github.com/nvkelso/natural-earth-vector/blob/master/geojson/ne_50m_land.geojson
Usage: python generate_planet.py ne_50m_land.geojson (NumPy, SciPy, Pillow).
The application uses only the bundled results. Relief, climate, weather and lights are illustrative.
"""
import json
import sys
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw
from scipy.ndimage import map_coordinates, distance_transform_edt, gaussian_filter

dest = Path(__file__).resolve().parents[1] / "Astrarium" / "Assets"
w, h = 2048, 1024
mask = Image.new("L", (w, h))
draw = ImageDraw.Draw(mask)
for feature in json.loads(Path(sys.argv[1]).read_text())["features"]:
    geometry = feature["geometry"]
    polygons = geometry["coordinates"] if geometry["type"] == "MultiPolygon" else [geometry["coordinates"]]
    for rings in polygons:
        for i, ring in enumerate(rings):
            draw.polygon([((x + 180) * w / 360, (90 - y) * h / 180) for x, y in ring], fill=255 if i == 0 else 0)
land = np.asarray(mask) > 0
y, x = np.mgrid[0:h, 0:w].astype("float32")
lon, lat = x * 360 / w - 180, 90 - y * 180 / h
rng = np.random.default_rng(317)

def noise(scale, xx=x, yy=y):
    a = rng.normal(size=(int(h / scale) + 4, int(w / scale) + 4)).astype("float32")
    return map_coordinates(a, [yy / scale + 1, xx / scale + 1], order=3, mode="wrap")

def region(cx, cy, rx, ry):
    return np.exp(-((lon - cx) / rx) ** 2 - ((lat - cy) / ry) ** 2)

detail = noise(26) * .30 + noise(9) * .19 + noise(3) * .14 + noise(1.4) * .07
dry = np.clip(1.55 * region(20, 24, 36, 13) + 1.2 * region(49, 28, 17, 15) + 1.7 * region(135, -25, 20, 16) +
              region(82, 41, 27, 9) + region(-111, 33, 15, 12) + region(18, -25, 12, 9) + region(-68, -36, 9, 20) + .12 * detail, 0, 1)
steppe = np.clip(.35 + .32 * np.cos(np.radians(lat * 5.5 - 190)) + .20 * noise(72) + detail * .2, 0, 1) * (1 - dry)
def mix(a, b, f):
    return a * (1 - f[..., None]) + b * f[..., None]
soil = mix(np.array([57, 82, 69]), np.array([155, 147, 110]), steppe)
soil = mix(soil, np.array([207, 175, 123]), dry)
rock = np.clip(region(85, 31, 26, 6) + region(-72, -21, 5, 40) + region(-113, 48, 8, 23) + region(12, 46, 7, 3) + region(38, 8, 5, 14), 0, 1)
relief = np.abs(noise(9, x + 14 * noise(31), y)) + .5 * np.abs(noise(3))
soil += ((np.gradient(relief, axis=0) * 77 * (.16 + rock)) + detail * 14)[..., None]
ice = np.clip((np.abs(lat) - 67) / 15 + detail * .3 + 1.4 * region(-42, 76, 10, 15) + rock * .45, 0, 1)
soil = mix(soil, np.array([225, 234, 229]), ice)
shore = np.exp(-distance_transform_edt(~land) / 6)
sea = mix(np.array([29, 60, 85]), np.array([52, 111, 118]), shore)
sea += (detail * 7 + noise(82) * 4)[..., None]
base = np.where(land[..., None], soil, sea)
base = mix(base, np.array([197, 217, 219]), np.clip((lat - 83 + noise(21) * 1.2) / 5, 0, 1))
# Curl the sampling coordinates to produce spiral cloud bands over both land and ocean.
xx, yy = x.copy(), y.copy()
for _ in range(58):
    cx, cy = rng.uniform(0, w), rng.uniform(0, h)
    radius = rng.uniform(20, 82)
    dx, dy = xx - cx, yy - cy
    twist = np.exp(-(dx * dx + dy * dy) / radius ** 2) * rng.uniform(-3.6, 3.6)
    xx, yy = cx + dx * np.cos(twist) - dy * np.sin(twist), cy + dx * np.sin(twist) + dy * np.cos(twist)
yy += 14 * np.sin(xx / 60) + 5 * noise(22)
weather = noise(39, xx * .64, yy * 2.2) * .53 + noise(14, xx * .62, yy * 2.0) * .28 + noise(5, xx, yy * 1.7) * .14 + detail * .18
cloud = np.clip((weather - .12 - .55 * dry) * 1.55, 0, .87)
base = mix(base, np.array([232, 238, 236]), cloud)
Image.fromarray(np.uint8(np.clip(base, 0, 255))).save(dest / "Earth.jpg", quality=94, subsampling=0)
city = (.10 + .53 * np.exp(-distance_transform_edt(land) / 8)) * (1 - ice) * (1 - dry * .85)
city *= .3 + region(15, 48, 25, 14) * 3 + region(95, 30, 38, 15) * 2 + region(-84, 40, 15, 10) * 2
lights = (rng.random((h, w)) < city * .15) * land * (1 - cloud) * rng.uniform(.3, 1, (h, w))
Image.fromarray(np.uint8(np.clip(lights + gaussian_filter(lights, 1.3), 0, 1) * 255)).save(dest / "Lights.png")
chart = np.where(land[...,None], np.array([61,77,85]), np.array([18,32,51])).astype(float)
chart += (np.exp(-distance_transform_edt(land) / 1.4) * land * 57 + detail * 3)[..., None]
Image.fromarray(np.uint8(chart)).save(dest / "Atlas.jpg", quality=92)
