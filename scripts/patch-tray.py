#!/usr/bin/env python3
"""WinkyIME - disable the engine's own notification-area entries.

Weasel 0.18.0 ships two ways to put a W icon in the taskbar notification area,
and both carry the legacy 12-item Weasel menu (输入法设定 / 用户词典管理 /
帮助文档 / 参加讨论 / 检查新版本 ...):

  1. WeaselServer.exe  WeaselTrayIcon::Create  -> CSystemTray tray icon.
     `style/display_tray_icon: false` is broken upstream for this icon: the
     icon is added before the style is applied and WeaselTrayIcon::Refresh()
     only removes it when m_mode != INITIAL, so it stays forever.
     Patch: make WeaselTrayIcon::Create() return TRUE immediately. The tray
     window is never created; the server keeps running for all IME work.

  2. weaselx64.dll / weasel.dll  CLangBarItemButton (TSF language-bar button).
     Explorer shows it in the tray as the IME indicator; right-clicking it
     pops the same legacy Weasel menu from the module's RT_MENU resources.
     Patch: clear TF_LBI_STYLE_SHOWNINTRAY in GetInfo and make GetStatus()
     always report TF_LBI_STATUS_HIDDEN. The TSF input method itself is not
     affected; the system input indicator stays as Windows' own UI.

The replacements are fixed bytes for the pinned Weasel 0.18.0 binaries and
fail loudly if the signatures do not match, so a future engine bump cannot
silently skip or corrupt the patch.

Usage: python scripts/patch-tray.py --root <dir with WeaselServer.exe, weaselx64.dll, weasel.dll>
"""
import argparse
import struct
import sys
from pathlib import Path

# (file, rva, original bytes, patched bytes, description)
PATCHES = [
    (
        "WeaselServer.exe",
        0xAB260,
        bytes.fromhex("48895c2418555657"),
        bytes.fromhex("b801000000c3"),
        "WeaselTrayIcon::Create -> return TRUE (no engine tray icon)",
    ),
    (
        "weaselx64.dll",
        0x8DA5,
        bytes.fromhex("02000300"),
        bytes.fromhex("00000300"),
        "CLangBarItemButton::GetInfo dwStyle: clear TF_LBI_STYLE_SHOWNINTRAY",
    ),
    (
        "weaselx64.dll",
        0x8DD0,
        bytes.fromhex("8b4134890233c0c3"),
        bytes.fromhex("c7020100000031c0c3"),
        "CLangBarItemButton::GetStatus -> always TF_LBI_STATUS_HIDDEN",
    ),
    (
        "weasel.dll",
        0x8D62,
        bytes.fromhex("02000300"),
        bytes.fromhex("00000300"),
        "CLangBarItemButton::GetInfo dwStyle: clear TF_LBI_STYLE_SHOWNINTRAY (32-bit)",
    ),
    (
        "weasel.dll",
        0x8D80,
        bytes.fromhex("558bec8b45088b48248b450c890833c05dc20800"),
        bytes.fromhex("8b442404c7000100000033c0c20800"),
        "CLangBarItemButton::GetStatus -> always TF_LBI_STATUS_HIDDEN (32-bit)",
    ),
]


def section_table(raw):
    """Return [(va, vsize, raw_off, raw_size)] from a PE32/PE32+ file."""
    e_lfanew = struct.unpack_from("<I", raw, 0x3C)[0]
    nsec = struct.unpack_from("<H", raw, e_lfanew + 6)[0]
    opt_size = struct.unpack_from("<H", raw, e_lfanew + 20)[0]
    secs = []
    for i in range(nsec):
        off = e_lfanew + 24 + opt_size + i * 40
        vsize, va, raw_size, raw_off = struct.unpack_from("<IIII", raw, off + 8)
        secs.append((va, vsize, raw_off, raw_size))
    return secs


def rva_to_offset(secs, rva):
    for va, vsize, raw_off, raw_size in secs:
        if va <= rva < va + max(vsize, raw_size):
            return raw_off + (rva - va)
    raise ValueError("RVA 0x%X not in any section" % rva)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--root", required=True)
    args = ap.parse_args()
    root = Path(args.root)

    files = {}
    dirty = set()
    for name, rva, orig, patched, desc in PATCHES:
        path = root / name
        if not path.exists():
            # weasel.dll etc. must exist in an install/stage dir
            print("[patch-tray] missing: %s" % path, file=sys.stderr)
            return 2
        if name not in files:
            files[name] = bytearray(path.read_bytes())
        raw = files[name]
        secs = section_table(raw)
        try:
            fo = rva_to_offset(secs, rva)
        except ValueError as exc:
            print("[patch-tray] %s: %s" % (name, exc), file=sys.stderr)
            return 3
        width = max(len(orig), len(patched))
        cur = bytes(raw[fo:fo + width])
        if cur[:len(patched)] == patched:
            print("[patch-tray] already patched: %s @0x%X (%s)" % (name, rva, desc))
            continue
        if cur[:len(orig)] != orig:
            print(
                "[patch-tray] %s @0x%X: unexpected bytes %s (expected %s)"
                % (name, rva, cur[:len(orig)].hex(), orig.hex()),
                file=sys.stderr,
            )
            print("              engine binaries differ from the pinned 0.18.0 build; refusing to patch.", file=sys.stderr)
            return 4
        raw[fo:fo + len(patched)] = patched
        dirty.add(name)
        print("[patch-tray] patched %s @0x%X (%s)" % (name, rva, desc))

    for name in dirty:
        (root / name).write_bytes(bytes(files[name]))
    print("[patch-tray] ok: %s" % root)
    return 0


if __name__ == "__main__":
    sys.exit(main())
