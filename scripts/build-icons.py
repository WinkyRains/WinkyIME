#!/usr/bin/env python3
"""WinkyIME status & app icons: single source of truth -> SVG + Windows .ico.

Pure standard library. Run: python scripts/build-icons.py

The W mark is traced from assets/winkyime-logo.png (1536x1536):
  centerline (3.88,5.57) -> (6.08,10.21) -> (8.00,5.57) -> (9.92,10.21) -> (12.13,5.57)
  stroke width 1.90, round caps & joins.
Scaled 1.40x horizontally / 1.80x vertically with a fixed 1.45 stroke on a
full-bleed 16x16 tile: the W fills the square instead of floating as a thin
strip, while keeping a >=1px gap between strokes at 16px (scaling the stroke
along with the geometry made the four strokes collide into a blob).

State distinction relies on colour and silhouette, not tiny badges:
  Chinese  -> light tile + black W
  English  -> macOS-blue tile + white W
  Caps Lock-> dark tile + white up arrow (no W at all)
  Full/half-> W with a blue / grey bar under it
"""
import math
import os
import struct
import zlib

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SVG_DIR = os.path.join(ROOT, "assets", "icons")
ICO_DIR = os.path.join(ROOT, "icons")
SIZES = [16, 24, 32, 48, 64]
SS = 4  # supersampling factor

BG = (244, 244, 247, 255)       # #F4F4F7, Chinese mode
INK = (17, 17, 17, 255)         # #111111, from the W logo
ACCENT = (0, 122, 255, 255)     # #007AFF, English mode & candidate highlight
MUTED = (142, 142, 150, 255)    # half-width ring
WHITE = (255, 255, 255, 255)
DARK = (28, 28, 32, 255)        # #1C1C20, caps / reload
CLEAR = (0, 0, 0, 0)


def rect(x, y, w, h, r, color=BG):
    return ("rect", x, y, w, h, r, color)


def line(x1, y1, x2, y2, width, color=INK):
    return ("line", x1, y1, x2, y2, width, color)


def circle(cx, cy, r, color=INK):
    return ("circle", cx, cy, r, color)


def ring(cx, cy, r, width, color=INK):
    return ("ring", cx, cy, r, width, color)


def dist_to_segment(px, py, x1, y1, x2, y2):
    dx, dy = x2 - x1, y2 - y1
    l2 = dx * dx + dy * dy
    if l2 == 0:
        return math.hypot(px - x1, py - y1)
    t = max(0.0, min(1.0, ((px - x1) * dx + (py - y1) * dy) / l2))
    return math.hypot(px - (x1 + t * dx), py - (y1 + t * dy))


def sdf(shape, px, py):
    kind = shape[0]
    if kind == "rect":
        _, x, y, w, h, r, _ = shape
        cx, cy = x + w / 2, y + h / 2
        qx = abs(px - cx) - (w / 2 - r)
        qy = abs(py - cy) - (h / 2 - r)
        return math.hypot(max(qx, 0.0), max(qy, 0.0)) + min(max(qx, qy), 0.0) - r
    if kind == "line":
        _, x1, y1, x2, y2, width, _ = shape
        return dist_to_segment(px, py, x1, y1, x2, y2) - width / 2
    if kind == "circle":
        _, cx, cy, r, _ = shape
        return math.hypot(px - cx, py - cy) - r
    if kind == "ring":
        _, cx, cy, r, width, _ = shape
        return abs(math.hypot(px - cx, py - cy) - r) - width / 2
    raise ValueError(kind)


def render(shapes, size, ss=SS):
    """Render 16x16 logical shapes at `size` px with supersampling."""
    hi = size * ss
    scale = hi / 16.0
    rgba = bytearray(hi * hi * 4)
    for iy in range(hi):
        py = (iy + 0.5) / scale
        for ix in range(hi):
            px = (ix + 0.5) / scale
            r, g, b, a = CLEAR
            for shape in shapes:
                color = shape[-1]
                cov = 1.0 if sdf(shape, px, py) <= 0 else 0.0
                if cov <= 0:
                    continue
                sa = color[3] / 255.0 * cov
                da = a / 255.0
                oa = sa + da * (1 - sa)
                if oa <= 0:
                    continue
                r = int((color[0] * sa + r * da * (1 - sa)) / oa)
                g = int((color[1] * sa + g * da * (1 - sa)) / oa)
                b = int((color[2] * sa + b * da * (1 - sa)) / oa)
                a = int(round(oa * 255))
            idx = (iy * hi + ix) * 4
            rgba[idx:idx + 4] = bytes((r, g, b, a))

    out = bytearray(size * size * 4)
    n = ss * ss
    for y in range(size):
        for x in range(size):
            acc = [0, 0, 0, 0]
            for sy in range(ss):
                for sx in range(ss):
                    idx = ((y * ss + sy) * hi + (x * ss + sx)) * 4
                    for c in range(4):
                        acc[c] += rgba[idx + c]
            oidx = (y * size + x) * 4
            out[oidx:oidx + 4] = bytes(v // n for v in acc)
    return bytes(out)


def png_chunk(tag, data):
    return (struct.pack(">I", len(data)) + tag + data
            + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF))


def encode_png(w, h, rgba):
    raw = b"".join(b"\x00" + rgba[y * w * 4:(y + 1) * w * 4] for y in range(h))
    return (b"\x89PNG\r\n\x1a\n"
            + png_chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0))
            + png_chunk(b"IDAT", zlib.compress(raw, 9))
            + png_chunk(b"IEND", b""))


def encode_ico(images):
    """images: list of (size, png_bytes). PNG-compressed ICO entries (Vista+)."""
    count = len(images)
    header = struct.pack("<HHH", 0, 1, count)
    offset = 6 + 16 * count
    entries = []
    blobs = []
    for size, data in images:
        entries.append(struct.pack("<BBBBHHII",
                                   size if size < 256 else 0,
                                   size if size < 256 else 0,
                                   0, 0, 1, 32, len(data), offset))
        blobs.append(data)
        offset += len(data)
    return header + b"".join(entries) + b"".join(blobs)


def hex_color(color):
    return "#%02x%02x%02x" % color[:3]


def shape_to_svg(shape):
    kind = shape[0]
    color = hex_color(shape[-1])
    alpha = shape[-1][3] / 255.0
    opacity = "" if alpha >= 0.999 else ' opacity="%.3f"' % alpha
    if kind == "rect":
        _, x, y, w, h, r, _ = shape
        return (f'<rect x="{x:g}" y="{y:g}" width="{w:g}" height="{h:g}" '
                f'rx="{r:g}" fill="{color}"{opacity}/>')
    if kind == "line":
        _, x1, y1, x2, y2, width, _ = shape
        return (f'<line x1="{x1:g}" y1="{y1:g}" x2="{x2:g}" y2="{y2:g}" '
                f'stroke="{color}" stroke-width="{width:g}" '
                f'stroke-linecap="round" stroke-linejoin="round"{opacity}/>')
    if kind == "circle":
        _, cx, cy, r, _ = shape
        return f'<circle cx="{cx:g}" cy="{cy:g}" r="{r:g}" fill="{color}"{opacity}/>'
    if kind == "ring":
        _, cx, cy, r, width, _ = shape
        return (f'<circle cx="{cx:g}" cy="{cy:g}" r="{r:g}" fill="none" '
                f'stroke="{color}" stroke-width="{width:g}"{opacity}/>')
    raise ValueError(kind)


def svg_doc(shapes):
    body = "\n  ".join(shape_to_svg(s) for s in shapes)
    return ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 16 16" '
            'width="16" height="16" shape-rendering="geometricPrecision">\n  '
            + body + "\n</svg>\n")


def tile(bg=BG):
    """Full-bleed rounded square; no hairline border (it only muddied 16px)."""
    return [rect(0.0, 0.0, 16.0, 16.0, 2.8, bg)]


def w_mark(scale=1.40, color=INK, stroke=1.45, yscale=1.80):
    """Exact W geometry traced from assets/winkyime-logo.png, centered in 16x16.

    Geometry and stroke are scaled separately: scaling the stroke together
    with the mark closed the gaps between the four strokes to <0.4px at 16px.
    X and Y scale differ deliberately: the source logo is a wide 2:1 wordmark,
    so stretching it vertically lets the mark fill the square tile instead of
    floating as a thin strip with huge empty margins.
    """
    pts = [(3.88, 5.57), (6.08, 10.21), (8.00, 5.57),
           (9.92, 10.21), (12.13, 5.57)]
    p = [(8 + (x - 8) * scale, 8 + (y - 8) * yscale) for x, y in pts]
    return [line(*p[i], *p[i + 1], stroke, color) for i in range(4)]


ICONS = {
    # Chinese mode: light tile + bold black W
    "zh": tile(BG) + w_mark(color=INK),
    # English mode: blue tile + white W (colour distinguishes at a glance)
    "en": tile(ACCENT) + w_mark(color=WHITE),
    # Full / half width: narrow bar under the W (no overlap with the glyph)
    "full": tile(BG) + w_mark(color=INK)
            + [rect(5.2, 13.7, 5.6, 1.4, 0.7, ACCENT)],
    "half": tile(BG) + w_mark(color=INK)
            + [rect(5.2, 13.7, 5.6, 1.4, 0.7, MUTED)],
    # Caps Lock status: dark tile + plain up arrow, no W silhouette at all
    "caps": tile(DARK) + [
        line(8.0, 12.4, 8.0, 4.2, 2.0, WHITE),
        line(4.7, 7.5, 8.0, 4.2, 2.0, WHITE),
        line(8.0, 4.2, 11.3, 7.5, 2.0, WHITE),
        line(4.5, 13.1, 11.5, 13.1, 2.0, WHITE),
    ],
    # Deploy / reload indicator
    "reload": tile(DARK) + [
        line(4.6, 5.2, 11.4, 5.2, 1.7, WHITE),
        line(11.4, 5.2, 11.4, 10.8, 1.7, WHITE),
        line(11.4, 10.8, 4.6, 10.8, 1.7, WHITE),
        line(4.6, 10.8, 4.6, 8.6, 1.7, WHITE),
        line(6.6, 6.8, 4.6, 8.6, 1.7, WHITE),
        line(4.6, 8.6, 6.6, 10.4, 1.7, WHITE),
    ],
    # App / taskbar icon: same full-bleed tile as Chinese mode
    "tray": tile(BG) + w_mark(color=INK),
}


def main():
    os.makedirs(SVG_DIR, exist_ok=True)
    os.makedirs(ICO_DIR, exist_ok=True)

    for name, shapes in ICONS.items():
        with open(os.path.join(SVG_DIR, name + ".svg"), "w",
                  encoding="utf-8", newline="\n") as f:
            f.write(svg_doc(shapes))
        sizes = [16, 24, 32, 48, 64, 128, 256] if name == "tray" else SIZES
        ss = 2 if name == "tray" and sizes[-1] > 64 else SS
        images = [(s, encode_png(s, s, render(shapes, s, ss))) for s in sizes]
        ico_name = "winky-" + name + ".ico"
        with open(os.path.join(ICO_DIR, ico_name), "wb") as f:
            f.write(encode_ico(images))
        print(f"built {name}: {ico_name} ({', '.join(str(s) for s in sizes)}px)")

    # Full-size vector wordmark (512x512, same geometry as the icons)
    scale = 32.0
    logo_body = "\n  ".join(shape_to_svg(s)
                            for s in w_mark(scale=scale, yscale=scale,
                                            stroke=1.90 * scale))
    with open(os.path.join(ROOT, "assets", "winkyime-logo.svg"), "w",
              encoding="utf-8", newline="\n") as f:
        f.write('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512" '
                'width="512" height="512" shape-rendering="geometricPrecision">\n  '
                + logo_body + "\n</svg>\n")
    print("built assets/winkyime-logo.svg")


if __name__ == "__main__":
    main()
