#!/usr/bin/env python3
"""WinkyIME status icons: single source of truth -> SVG sources + Windows .ico files.

Pure standard library. Run: python scripts/build-icons.py
Outputs:
  assets/icons/*.svg   vector sources (16x16 viewBox)
  icons/*.ico          multi-size PNG-in-ICO for Rime schema/icon
  assets/winkyime-logo.svg  vector wordmark derived from WinkyIMELogo.png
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

BG = (17, 17, 17, 255)     # #111111, matches the W wordmark
FG = (255, 255, 255, 255)  # pure white
CLEAR = (0, 0, 0, 0)


def rect(x, y, w, h, r, color=FG):
    return ("rect", x, y, w, h, r, color)


def line(x1, y1, x2, y2, width, color=FG):
    return ("line", x1, y1, x2, y2, width, color)


def circle(cx, cy, r, color=FG):
    return ("circle", cx, cy, r, color)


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
    raise ValueError(kind)


def render(shapes, size):
    """Render 16x16 logical shapes at `size` px with supersampling."""
    hi = size * SS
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

    # Box-filter downsample
    out = bytearray(size * size * 4)
    n = SS * SS
    for y in range(size):
        for x in range(size):
            acc = [0, 0, 0, 0]
            for sy in range(SS):
                for sx in range(SS):
                    idx = ((y * SS + sy) * hi + (x * SS + sx)) * 4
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


def shape_to_svg(shape):
    kind = shape[0]
    color = "#%02x%02x%02x" % shape[-1][:3]
    alpha = shape[-1][3] / 255.0
    opacity = "" if alpha >= 0.999 else ' opacity="%.3f"' % alpha
    if kind == "rect":
        _, x, y, w, h, r, _ = shape
        return f'<rect x="{x:g}" y="{y:g}" width="{w:g}" height="{h:g}" rx="{r:g}" fill="{color}"{opacity}/>'
    if kind == "line":
        _, x1, y1, x2, y2, width, _ = shape
        return (f'<line x1="{x1:g}" y1="{y1:g}" x2="{x2:g}" y2="{y2:g}" '
                f'stroke="{color}" stroke-width="{width:g}" stroke-linecap="round"{opacity}/>')
    if kind == "circle":
        _, cx, cy, r, _ = shape
        return f'<circle cx="{cx:g}" cy="{cy:g}" r="{r:g}" fill="{color}"{opacity}/>'
    raise ValueError(kind)


def svg_doc(shapes):
    body = "\n  ".join(shape_to_svg(s) for s in shapes)
    return ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 16 16" '
            'width="16" height="16" shape-rendering="geometricPrecision">\n  '
            + body + "\n</svg>\n")


def base():
    return [rect(1, 1, 14, 14, 3.6, BG)]


def w_mark(scale=1.0, ox=0.0, oy=0.0, color=FG):
    """Rounded, heavy W inspired by WinkyIMELogo.png (16x16 space)."""
    def p(x, y):
        return (ox + x * scale, oy + y * scale)
    pts = [(2.1, 3.4), (5.4, 12.4), (8.0, 6.3), (10.6, 12.4), (13.9, 3.4)]
    return [line(*p(*pts[i]), *p(*pts[i + 1]), 2.75 * scale, color)
            for i in range(4)]


ICONS = {
    # Chinese mode: 「中」 geometric glyph
    "zh": base() + [
        rect(3.7, 4.4, 8.6, 6.6, 1.3, FG),
        rect(5.6, 6.3, 4.8, 2.8, 0.6, BG),
        line(8, 2.8, 8, 13.3, 1.9, FG),
    ],
    # ASCII / Latin mode: geometric 「A」
    "en": base() + [
        line(3.9, 13.0, 8.0, 3.2, 1.85, FG),
        line(8.0, 3.2, 12.1, 13.0, 1.85, FG),
        line(5.5, 9.5, 10.5, 9.5, 1.7, FG),
    ],
    # Full width: 「全」
    "full": base() + [
        line(8.0, 2.9, 3.8, 6.4, 1.55, FG),
        line(8.0, 2.9, 12.2, 6.4, 1.55, FG),
        line(5.4, 7.3, 10.6, 7.3, 1.45, FG),
        line(4.5, 10.0, 11.5, 10.0, 1.45, FG),
        line(8.0, 7.3, 8.0, 13.2, 1.45, FG),
        line(3.8, 13.2, 12.2, 13.2, 1.45, FG),
    ],
    # Half width: 「半」
    "half": base() + [
        line(5.6, 3.2, 4.5, 5.5, 1.5, FG),
        line(10.4, 3.2, 11.5, 5.5, 1.5, FG),
        line(4.4, 7.3, 11.6, 7.3, 1.5, FG),
        line(3.6, 10.3, 12.4, 10.3, 1.5, FG),
        line(8.0, 5.8, 8.0, 13.5, 1.5, FG),
    ],
    # Caps Lock status (visual asset; Windows/TSF owns the system-level indicator)
    "caps": base() + [
        line(8.0, 13.2, 8.0, 4.2, 2.0, FG),
        line(4.4, 7.8, 8.0, 4.2, 2.0, FG),
        line(8.0, 4.2, 11.6, 7.8, 2.0, FG),
        line(4.6, 13.2, 11.4, 13.2, 2.0, FG),
    ],
    # W wordmark on transparent background (tray / app icon)
    "tray": w_mark(0.92, 0.64, 0.64, BG),
    # Deploy / reload indicator
    "reload": base() + [
        line(4.3, 5.2, 11.7, 5.2, 1.6, FG),
        line(11.7, 5.2, 11.7, 10.8, 1.6, FG),
        line(11.7, 10.8, 4.3, 10.8, 1.6, FG),
        line(4.3, 10.8, 4.3, 8.6, 1.6, FG),
        line(6.8, 7.0, 4.3, 8.6, 1.6, FG),
        line(4.3, 8.6, 6.8, 10.2, 1.6, FG),
    ],
}


def main():
    os.makedirs(SVG_DIR, exist_ok=True)
    os.makedirs(ICO_DIR, exist_ok=True)

    for name, shapes in ICONS.items():
        with open(os.path.join(SVG_DIR, name + ".svg"), "w", encoding="utf-8", newline="\n") as f:
            f.write(svg_doc(shapes))
        images = [(s, encode_png(s, s, render(shapes, s))) for s in SIZES]
        with open(os.path.join(ICO_DIR, name + ".ico"), "wb") as f:
            f.write(encode_ico(images))
        print(f"built {name}: SVG + ICO ({', '.join(str(s) for s in SIZES)}px)")

    # Full-size vector wordmark (derived from the same rounded W geometry)
    scale = 32.0
    logo_body = "\n  ".join(shape_to_svg(s) for s in w_mark(scale, 0, 0, BG))
    with open(os.path.join(ROOT, "assets", "winkyime-logo.svg"), "w", encoding="utf-8", newline="\n") as f:
        f.write('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512" '
                'width="512" height="512" shape-rendering="geometricPrecision">\n  '
                + logo_body + "\n</svg>\n")
    print("built assets/winkyime-logo.svg")


if __name__ == "__main__":
    main()
