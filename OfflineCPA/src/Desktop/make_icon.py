"""Generates the app icon for the TrueBalance desktop app.

No downloaded art: the picture is drawn from the ledger theme's own colours
(docs/design/ledger-theme.md) - a green sheet with a red double margin rule on
the left, like the ruled sheet every screen uses.

Run from the project folder:  python make_icon.py
It writes App.ico next to itself.  [Inferred]
"""

import os
import struct
import zlib

# Tokens from OfflineCPA/frontend/src/shared/theme.css (light values).
GREEN = (0x22, 0x55, 0x3A, 0xFF)  # --green: the cover of the book
RED = (0xAD, 0x2A, 0x20, 0xFF)    # --red: the double margin rule
SHEET = (0xF7, 0xFA, 0xF3, 0xFF)  # --sheet: the ruled lines
CLEAR = (0x00, 0x00, 0x00, 0x00)  # transparent outside the rounded square


def draw(size):
    """A rounded green square, a red double rule on the left, three ruled lines."""
    px = [[CLEAR] * size for _ in range(size)]
    radius = max(2, size // 6)

    for y in range(size):
        for x in range(size):
            # Rounded corners: keep the pixel unless it falls outside the arc.
            cx = min(x, size - 1 - x)
            cy = min(y, size - 1 - y)
            if cx < radius and cy < radius and (radius - cx) ** 2 + (radius - cy) ** 2 > radius * radius:
                continue
            px[y][x] = GREEN

    u = max(1, size // 16)  # one grid unit for this size

    def vertical_bar(x0, width):
        for y in range(radius, size - radius):
            for x in range(x0, x0 + width):
                if 0 <= x < size:
                    px[y][x] = RED

    vertical_bar(3 * u, u)
    vertical_bar(3 * u + 2 * u, u)

    # Three ruled lines, like the columns of the pad.
    line_h = max(1, size // 32)
    first = size // 3
    step = max(2, size // 6)
    for i in range(3):
        y = first + i * step
        for x in range(6 * u + 2 * u, size - 3 * u):
            for dy in range(line_h):
                if 0 <= y + dy < size - radius:
                    px[y + dy][x] = SHEET

    return px


def png(px):
    """Encode RGBA rows as a PNG file, stdlib only."""
    height = len(px)
    width = len(px[0])
    raw = b"".join(
        b"\x00" + bytes(v for pixel in row for v in pixel)
        for row in px
    )

    def chunk(tag, data):
        body = struct.pack(">I", len(data)) + tag + data
        return body + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    return (
        b"\x89PNG\r\n\x1a\n"
        + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
        + chunk(b"IDAT", zlib.compress(raw, 9))
        + chunk(b"IEND", b"")
    )


def ico(images):
    """Wrap PNG images into a .ico container (PNG-in-ICO, supported since Vista)."""
    count = len(images)
    header = struct.pack("<HHH", 0, 1, count)
    entries = b""
    blobs = b""
    offset = 6 + 16 * count
    for size, data in images:
        side = 0 if size >= 256 else size
        entries += struct.pack("<BBBBHHII", side, side, 0, 0, 1, 32, len(data), offset)
        blobs += data
        offset += len(data)
    return header + entries + blobs


def main():
    sizes = [16, 24, 32, 48, 64, 128, 256]
    images = [(size, png(draw(size))) for size in sizes]
    here = os.path.dirname(os.path.abspath(__file__))
    out = os.path.join(here, "App.ico")
    with open(out, "wb") as f:
        f.write(ico(images))
    print("wrote", out, "with sizes", sizes)


if __name__ == "__main__":
    main()
