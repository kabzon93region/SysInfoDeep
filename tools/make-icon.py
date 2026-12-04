#!/usr/bin/env python3
"""Draws the SysInfoDeep application icon and packs it into assets/app.ico.

The icon is drawn procedurally (no external artwork): a dark rounded tile, a microchip
with pins and a green check mark, which reads as "verified hardware" even at 16 px.
Every size is rendered at 4x and downsampled, so small sizes stay crisp.

ASCII only. Logs to %TEMP% and to the console.
"""

import hashlib
import os
import sys
import tempfile
import time
from datetime import datetime

import numpy as np
from PIL import Image, ImageDraw

SIZES = [16, 24, 32, 48, 64, 128, 256]
SCALE = 4
TOP_RGB = (23, 42, 66)
BOTTOM_RGB = (10, 19, 33)
CHIP_RGB = (225, 234, 244)
CHIP_EDGE_RGB = (126, 148, 172)
PIN_RGB = (124, 145, 168)
CHECK_RGB = (47, 197, 91)

STARTED = time.time()
LOG_PATH = os.path.join(
    tempfile.gettempdir(),
    "sysinfodeep-icon-" + datetime.now().strftime("%Y%m%d-%H%M%S") + ".log",
)


def log(level: str, message: str) -> None:
    line = "[%s] %-5s %s" % (datetime.now().strftime("%H:%M:%S"), level, message)
    print(line, flush=True)
    with open(LOG_PATH, "a", encoding="utf-8") as handle:
        handle.write(line + "\n")


def rounded_mask(size: int, radius: int) -> Image.Image:
    mask = Image.new("L", (size, size), 0)
    draw = ImageDraw.Draw(mask)
    draw.rounded_rectangle([0, 0, size - 1, size - 1], radius=radius, fill=255)
    return mask


def gradient(size: int) -> Image.Image:
    rows = np.zeros((size, size, 3), dtype=np.uint8)
    for y in range(size):
        t = y / max(1, size - 1)
        rows[y, :] = [
            int(TOP_RGB[i] + (BOTTOM_RGB[i] - TOP_RGB[i]) * t) for i in range(3)
        ]
    return Image.fromarray(rows, "RGB").convert("RGBA")


def draw_icon(size: int) -> Image.Image:
    """Renders one icon size at SCALE times the resolution, then downsamples."""
    big = size * SCALE
    tile = Image.new("RGBA", (big, big), (0, 0, 0, 0))

    margin = max(1, int(big * 0.02))
    inner = big - 2 * margin
    body = gradient(inner)
    tile.paste(body, (margin, margin), rounded_mask(inner, int(big * 0.22)))

    draw = ImageDraw.Draw(tile)

    chip = int(big * 0.50)
    x0 = (big - chip) // 2
    y0 = (big - chip) // 2
    x1 = x0 + chip
    y1 = y0 + chip

    # Pins: six per side, evenly spaced along the middle of each edge.
    pin_length = int(big * 0.075)
    pin_thickness = max(2, int(big * 0.032))
    pins = 6
    span = chip * 0.62
    step = span / (pins - 1)
    first = (chip - span) / 2
    for index in range(pins):
        offset = first + step * index
        top = int(y0 + offset - pin_thickness / 2)
        left = int(x0 + offset - pin_thickness / 2)
        draw.rectangle([x0 - pin_length, top, x0 - 1, top + pin_thickness], fill=PIN_RGB)
        draw.rectangle([x1 + 1, top, x1 + pin_length, top + pin_thickness], fill=PIN_RGB)
        draw.rectangle([left, y0 - pin_length, left + pin_thickness, y0 - 1], fill=PIN_RGB)
        draw.rectangle([left, y1 + 1, left + pin_thickness, y1 + pin_length], fill=PIN_RGB)

    # Chip body.
    radius = int(chip * 0.18)
    outline = max(1, int(big * 0.007))
    draw.rounded_rectangle(
        [x0, y0, x1, y1], radius=radius, fill=CHIP_RGB, outline=CHIP_EDGE_RGB, width=outline
    )

    # Check mark inside the chip.
    points = [
        (x0 + chip * 0.26, y0 + chip * 0.52),
        (x0 + chip * 0.44, y0 + chip * 0.70),
        (x0 + chip * 0.76, y0 + chip * 0.30),
    ]
    draw.line(points, fill=CHECK_RGB, width=int(chip * 0.14), joint="curve")
    for point in points:
        radius_dot = int(chip * 0.07)
        draw.ellipse(
            [point[0] - radius_dot, point[1] - radius_dot, point[0] + radius_dot, point[1] + radius_dot],
            fill=CHECK_RGB,
        )

    return tile.resize((size, size), Image.LANCZOS)


def main() -> int:
    root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    assets = os.path.join(root, "assets")
    icon_path = os.path.join(assets, "app.ico")
    preview_path = os.path.join(assets, "app-preview.png")

    log("INFO", "start: sizes=%s, output=%s, log=%s" % (SIZES, icon_path, LOG_PATH))

    if not os.path.isdir(assets):
        os.makedirs(assets)
        log("INFO", "created folder: " + assets)

    log("INFO", "== stage 1/3: render sizes ==")
    images = []
    for index, size in enumerate(SIZES, start=1):
        images.append(draw_icon(size))
        log("INFO", "[%d/%d] size %d px ... ok" % (index, len(SIZES), size))

    log("INFO", "== stage 2/3: write .ico ==")
    largest = images[-1]
    largest.save(
        icon_path,
        format="ICO",
        sizes=[(size, size) for size in SIZES],
    )
    size_bytes = os.path.getsize(icon_path)
    log("INFO", "ico written: %d bytes" % size_bytes)

    log("INFO", "== stage 3/3: write preview ==")
    icon_png = os.path.join(assets, "app-icon.png")
    images[-1].save(icon_png, format="PNG")
    log("INFO", "icon png written: " + icon_png)
    # 256 px next to 48, 32 and 16 px blown up with NEAREST, so small sizes can be judged.
    width = 256 + 24 + 48 * 4 + 24 + 32 * 4 + 24 + 16 * 4
    preview = Image.new("RGBA", (width, 256), (24, 24, 24, 255))
    preview.paste(images[-1], (0, 0), images[-1])
    x = 256 + 24
    for index in (3, 2, 0):
        small = images[index]
        blown = small.resize((small.size[0] * 4, small.size[1] * 4), Image.NEAREST)
        preview.paste(blown, (x, (256 - blown.size[1]) // 2), blown)
        x += blown.size[0] + 24
    preview.save(preview_path, format="PNG")
    log("INFO", "preview written: " + preview_path)

    with open(icon_path, "rb") as handle:
        digest = hashlib.sha256(handle.read()).hexdigest()

    elapsed = round(time.time() - STARTED, 2)
    log("INFO", "done: OK, %ss, sha256=%s, log=%s" % (elapsed, digest, LOG_PATH))
    return 0


if __name__ == "__main__":
    sys.exit(main())
