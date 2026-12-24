#!/usr/bin/env python3
"""
بناء طبقة OSM محلية (MBTiles) لمنطقة طرابلس الكبرى — docs/phase-0/10 قرار D-07.

- ينزّل بلاطات PNG من خوادم OpenStreetMap العامة لحدود bbox ويكتبها في ملف MBTiles
  واحد (صيغة TMS القياسية) تقرأها واجهة الخريطة بلا اعتماد دائم على الإنترنت.
- أذواق الاستخدام: وكيل مستخدم محدَّد، انتظار بين الطلبات، إعادة محاولة محدودة،
  واستئناف عند الإعادة (يتجاهل البلاطات الموجودة) — حدّ أعلى بلاطات(bbox × أقصى zoom).
- البلاطات تخضع لشروط استخدام خوادم OSM: الاستخدام المحدود للاستعداد الشخصي مقبول،
  وما دون ~1000 بلاطة بهذا النطاق يبقى صغيراً. لإنتاج رسم/واسع استخدم Geofabrik
  وosmium/tilemaker بدل هذا السكربت.

الاستخدام:
    python3 tools/map/build_mbtiles.py --out src/ECDMS.Desktop/map/tripoli.mbtiles
"""

from __future__ import annotations

import argparse
import math
import os
import sqlite3
import sys
import time
import urllib.error
import urllib.request

# حدود منطقة طرابلس (البلدية وأطرافها) — قابلة للتعديل عبر --bounds
DEFAULT_BOUNDS = (13.02, 32.78, 13.36, 32.99)  # (west, south, east, north)
DEFAULT_MAX_ZOOM = 15  # دقة ~4 متر/بكسل عند خط عرض 33 — كافية لشاشات المدينة

ATTRIBUTION = "© OpenStreetMap contributors"
USER_AGENT = "ECDMS-MapBuilder/1.0 (Tripoli Municipality offline basemap setup)"

TILE_URL = "https://tile.openstreetmap.org/{z}/{x}/{y}.png"


def lon_to_tile_x(lon: float, zoom: int) -> float:
    return ((lon + 180.0) / 360.0) * (1 << zoom)


def lat_to_tile_y(lat: float, zoom: int) -> float:
    """إحداثيات XYZ (صفر يسار فوق) — تُقلب لاحقاً إلى TMS عند الحفظ."""
    radians = math.radians(lat)
    return (1.0 - math.asinh(math.tan(radians)) / math.pi) / 2.0 * (1 << zoom)


def fetch(url: str, retries: int = 3, timeout: int = 30) -> bytes:
    last_error: Exception | None = None
    for attempt in range(retries):
        try:
            request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
            with urllib.request.urlopen(request, timeout=timeout) as response:
                return response.read()
        except urllib.error.HTTPError as error:
            last_error = error
            if error.code in (404, 410):  # بلاطة خارج التغطية الفعلية — ليست خطأ
                return b""
            if error.code == 429:
                time.sleep(3.0 * (attempt + 1))
                continue
            time.sleep(1.0 * (attempt + 1))
        except Exception as error:  # noqa: BLE001 — شبكة: أي فشل يستحق إعادة المحاولة
            last_error = error
            time.sleep(1.0 * (attempt + 1))
    raise RuntimeError(f"tile fetch failed after {retries} attempts: {url}: {last_error}")


def ensure_schema(connection: sqlite3.Connection) -> None:
    connection.executescript(
        """
        CREATE TABLE IF NOT EXISTS metadata (
            name  TEXT NOT NULL PRIMARY KEY,
            value TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS tiles (
            zoom_level  INTEGER NOT NULL,
            tile_column INTEGER NOT NULL,
            tile_row    INTEGER NOT NULL,
            tile_data   BLOB NOT NULL,
            PRIMARY KEY (zoom_level, tile_column, tile_row)
        );
        """
    )
    connection.commit()


def write_metadata(
    connection: sqlite3.Connection,
    bounds: tuple[float, float, float, float],
    min_zoom: int,
    max_zoom: int,
) -> None:
    west, south, east, north = bounds
    center_lon = (west + east) / 2.0
    center_lat = (south + north) / 2.0
    center_zoom = (min_zoom + max_zoom) // 2
    rows = {
        "name": "ECDMS — طرابلس (OSM)",
        "type": "baselayer",
        "version": "1.0",
        "description": "طبقة أساس محلية لمنظومة ECDMS — مبنية من بلاطات OpenStreetMap",
        "format": "png",
        "bounds": f"{west},{south},{east},{north}",
        "center": f"{center_lon},{center_lat},{center_zoom}",
        "minzoom": str(min_zoom),
        "maxzoom": str(max_zoom),
        "attribution": ATTRIBUTION,
    }
    for name, value in rows.items():
        connection.execute(
            "INSERT INTO metadata (name, value) VALUES (?, ?) "
            "ON CONFLICT(name) DO UPDATE SET value = excluded.value",
            (name, value),
        )
    connection.commit()


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", required=True, help="مسار ملف MBTiles الناتج")
    parser.add_argument(
        "--bounds",
        type=float,
        nargs=4,
        default=DEFAULT_BOUNDS,
        metavar=("W", "S", "E", "N"),
        help="حدود bbox بالدرجات (افتراضي: طرابلس)",
    )
    parser.add_argument("--max-zoom", type=int, default=DEFAULT_MAX_ZOOM)
    parser.add_argument(
        "--delay",
        type=float,
        default=0.15,
        help="انتظار ثوانٍ بين الطلبات (لبقائية خوادم OSM)",
    )
    args = parser.parse_args()

    west, south, east, north = args.bounds
    min_zoom = 0

    os.makedirs(os.path.dirname(os.path.abspath(args.out)), exist_ok=True)
    fresh = not os.path.exists(args.out)
    connection = sqlite3.connect(args.out)
    ensure_schema(connection)
    if fresh:
        write_metadata(connection, (west, south, east, north), min_zoom, args.max_zoom)

    jobs: list[tuple[int, int, int]] = []
    for zoom in range(min_zoom, args.max_zoom + 1):
        x0 = int(math.floor(lon_to_tile_x(west, zoom)))
        x1 = int(math.floor(lon_to_tile_x(east, zoom)))
        y0 = int(math.floor(lat_to_tile_y(north, zoom)))  # الشمال أصغر y في XYZ
        y1 = int(math.floor(lat_to_tile_y(south, zoom)))
        for x in range(min(x0, x1), max(x0, x1) + 1):
            for y in range(min(y0, y1), max(y0, y1) + 1):
                jobs.append((zoom, x, y))

    existing = {
        (z, x, row)
        for z, x, row in connection.execute(
            "SELECT zoom_level, tile_column, tile_row FROM tiles"
        )
    }
    pending = [
        (z, x, y)
        for z, x, y in jobs
        if (z, x, ((1 << z) - 1 - y)) not in existing  # XYZ → TMS
    ]

    total = len(pending)
    print(f"tiles: {total} pending / {len(jobs)} in bounds (z{min_zoom}-{args.max_zoom})", flush=True)
    if total == 0:
        print("nothing to do — MBTiles is complete", flush=True)
        return 0

    downloaded = failed = empty = 0
    started = time.time()
    for index, (zoom, x, y) in enumerate(pending, start=1):
        try:
            data = fetch(TILE_URL.format(z=zoom, x=x, y=y))
        except Exception as error:  # noqa: BLE001 — نستمر ونكتب تقرير الفشل في النهاية
            failed += 1
            print(f"FAILED z{zoom}/{x}/{y}: {error}", flush=True)
            continue
        if not data:
            empty += 1
        else:
            tms_row = (1 << zoom) - 1 - y
            connection.execute(
                "INSERT OR REPLACE INTO tiles (zoom_level, tile_column, tile_row, tile_data) "
                "VALUES (?, ?, ?, ?)",
                (zoom, x, tms_row, data),
            )
            downloaded += 1
            if downloaded % 50 == 0:
                connection.commit()
        time.sleep(args.delay)
        if index % 100 == 0:
            rate = index / max(time.time() - started, 0.1)
            print(f"progress: {index}/{total} ({rate:.1f} tiles/s)", flush=True)

    connection.commit()
    connection.close()

    print(
        f"done: downloaded={downloaded} empty={empty} failed={failed} "
        f"output={os.path.abspath(args.out)}",
        flush=True,
    )
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
