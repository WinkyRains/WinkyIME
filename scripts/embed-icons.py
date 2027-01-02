#!/usr/bin/env python3
"""Embed WinkyIME icons into the Weasel binaries' own resource icon groups.

Why this exists: the Windows taskbar input indicator and the TSF language bar
fall back to the icon groups compiled into weasel.dll (IDI_WEASEL 100, IDI_EN
101, IDI_ZH 102, IDI_RELOAD 103).  Editing icons/*.ico alone cannot touch those
embedded originals - they are read straight out of C:\\Windows\\System32\\
weasel.dll when a schema icon is unset or before a schema is loaded.

Keeps every existing RT_ICON id, RT_GROUP_ICON id, language id and entry size;
only the pixel payloads and directory size table are rebuilt:
  * <= 64 px -> 32-bit DIB (BITMAPINFOHEADER + BGRA + AND mask)
  * >= 128 px -> PNG (what upstream uses for 256 px frames)

Run after build-icons.py:
  python scripts/embed-icons.py [--root DIR]
"""
import argparse
import importlib.util
import os
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))

RT_ICON = 3
RT_GROUP_ICON = 14


def _load(name, filename):
    spec = importlib.util.spec_from_file_location(name, os.path.join(HERE, filename))
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


rb = _load("rebrand_binaries", "rebrand-binaries.py")
bi = _load("build_icons", "build-icons.py")

# Which generated icon set each embedded icon group should show.
GROUP_PLANS = {
    "weasel.dll": {"default": "zh", 100: "zh", 101: "en", 102: "zh", 103: "reload"},
    "weaselx64.dll": {"default": "zh", 100: "zh", 101: "en", 102: "zh", 103: "reload"},
    "WeaselServer.exe": {"default": "zh", 100: "zh", 101: "en", 102: "zh",
                         103: "reload", 106: "full", 107: "half"},
    "WeaselDeployer.exe": {"default": "tray"},
    "WeaselSetup.exe": {"default": "tray"},
    "uninstall.exe": {"default": "tray"},
}

_cache = {}


def icon_payload(name, size):
    key = (name, size)
    if key in _cache:
        return _cache[key]
    shapes = bi.ICONS[name]
    if size >= 128:
        rgba = bi.render(shapes, size, 2)
        data = bi.encode_png(size, size, rgba)
    else:
        rgba = bi.render(shapes, size, 4)
        header = struct.pack("<IiiHHIIiiII", 40, size, size * 2, 1, 32, 0,
                             size * size * 4, 0, 0, 0, 0)
        pixels = bytearray()
        for y in range(size - 1, -1, -1):
            row = y * size * 4
            for x in range(size):
                r, g, b, a = rgba[row + x * 4:row + x * 4 + 4]
                pixels += bytes((b, g, r, a))
        mask_row = ((size + 31) // 32) * 4
        data = header + bytes(pixels) + b"\x00" * (mask_row * size)
    _cache[key] = data
    return data


def walk_icon_groups(pe):
    """Return {group_id: (lang_id, [(width, height, planes, bpp, icon_id)])}."""
    rrva, _ = pe.res_dir
    root = pe.r2o(rrva)
    groups = {}

    def read_group_data(sub, lang_holder):
        de = pe.r2o(rrva + sub)
        drva, dsz, _, _ = struct.unpack_from("<IIII", pe.d, de)
        fo = pe.r2o(drva)
        blob = bytes(pe.d[fo:fo + dsz])
        reserved, typ, count = struct.unpack_from("<HHH", blob, 0)
        entries = []
        for k in range(count):
            w, h, cc, rsv, planes, bpp, bytesz, idx = struct.unpack_from(
                "<BBBBHHIH", blob, 6 + k * 14)
            entries.append((w or 256, h or 256, planes or 1, bpp or 32, idx))
        return lang_holder, entries

    def walk(off, level, type_id, name_id):
        _, _, _, _, nn, ni = struct.unpack_from("<IIHHHH", pe.d, off)
        for i in range(nn + ni):
            name, sub = struct.unpack_from("<II", pe.d, off + 16 + i * 8)
            if level == 0:
                walk(pe.r2o(rrva + (sub & 0x3FFFFFFF)), 1, name, 0)
            elif level == 1:
                if sub & 0x80000000:
                    walk(pe.r2o(rrva + (sub & 0x3FFFFFFF)), 2, type_id, name)
                elif type_id == RT_GROUP_ICON:
                    lang, entries = read_group_data(sub, 0)
                    groups[name_id] = (lang, entries)
            else:
                if type_id == RT_GROUP_ICON:
                    lang, entries = read_group_data(sub, name)
                    groups[name_id] = (lang, entries)

    walk(root, 0, 0, 0)
    return groups


def build_updates(pe, plan):
    updates = []
    for gid, (lang, entries) in sorted(walk_icon_groups(pe).items()):
        icon_name = plan.get(gid, plan["default"])
        grp = bytearray(struct.pack("<HHH", 0, 1, len(entries)))
        for w, h, planes, bpp, idx in entries:
            size = w if w == h else max(w, h)
            data = icon_payload(icon_name, size)
            # Update RT_ICON with the same id/language; replace directory entry.
            updates.append((RT_ICON, idx, lang, data))
            grp += struct.pack("<BBBBHHIH", 0 if size >= 256 else size,
                               0 if size >= 256 else size, 0, 0,
                               1, 32, len(data), idx)
        updates.append((RT_GROUP_ICON, gid, lang, bytes(grp)))
    return updates


def embed_file(path, plan):
    data = open(path, "rb").read()
    pe = rb.PE(data)
    updates = build_updates(pe, plan)
    if not updates:
        return "no icon groups"
    out = rb.apply_resource_updates(path, updates)
    with open(path, "wb") as f:
        f.write(out)
    return "%d icon resources, %d groups" % (
        sum(1 for u in updates if u[0] == RT_ICON),
        sum(1 for u in updates if u[0] == RT_GROUP_ICON))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--root", default=r"C:\Program Files\WinkyIME")
    args = ap.parse_args()
    failed = False
    for name, plan in GROUP_PLANS.items():
        p = os.path.join(args.root, name)
        if not os.path.exists(p):
            print("SKIP %s (missing)" % name)
            continue
        try:
            msg = embed_file(p, plan)
            ok, err = rb.verify_loadable(p, name.lower().endswith(".exe"))
            print("%s %s: %s, loader ok=%s err=%d" % (
                "OK  " if ok else "FAIL", name, msg, ok, err))
            failed |= not ok
        except Exception as e:
            failed = True
            print("FAIL %s: %s" % (name, e))
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
