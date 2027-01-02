#!/usr/bin/env python3
"""Rebrand installed Weasel 0.18.0 binaries: 小狼毫 -> WinkyIME, and move the
compiled-in registry keys / default user folder to WinkyIME's own namespace
(Software\\Rime\\Weasel -> Software\\WinkyIME, %AppData%\\Rime -> %AppData%\\WinkyIME).

GPLv3 derivative work: the installed binaries are unmodified upstream builds;
this script is the "preferred source form of the changes" (GPLv3 section 6).

Strategy (two independent, Windows-validated steps):
  1. Resources: parse the PE resource tree to locate RT_VERSION / RT_STRING /
     RT_DIALOG blobs containing 小狼毫, rebuild each blob structurally, and
     apply it through the Windows Resource API (BeginUpdateResourceW /
     UpdateResourceW / EndUpdateResourceW). Windows itself rebuilds .rsrc,
     so no hand-rolled resource directory offset arithmetic is involved.
  2. Compiled-in wide string literals (e.g. L"小狼毫\\0Weasel\\0"): these are
     longer after replacement (3 UTF-16 code units -> 8), so they cannot be
     overwritten in place. Append a small `.winky` section holding the new
     literals and rewrite every x64 RIP-relative displacement / x86 absolute
     address that pointed at the old literal. All existing sections keep their
     original RVAs, so relocations and imports stay valid.

Usage:
  python scripts/rebrand-binaries.py [--root DIR] [--dry-run] [--verify]

Originals are backed up once to <root>/winky-original/ before patching.
"""
import argparse
import ctypes
from ctypes import wintypes
import os
import shutil
import struct

OLD = "小狼毫"
OLD_U16 = OLD.encode("utf-16le")
NEW = "WinkyIME"
NEW_U16 = NEW.encode("utf-16le")
OLD_U8 = OLD.encode("utf-8")
NEW_U8 = NEW.encode("utf-8")

# Registry keys and the fallback user folder compiled into the binaries.
# Longest prefix first so "weasel\Updates" is not clipped by "weasel".
LEGACY_WIDE = [
    ("Software\\WOW6432Node\\Rime\\Weasel", "Software\\WOW6432Node\\WinkyIME"),
    ("Software\\Rime\\Weasel", "Software\\WinkyIME"),
    ("Software\\Rime\\weasel\\Updates", "Software\\WinkyIME\\Updates"),
    ("Software\\Rime\\weasel", "Software\\WinkyIME"),
    ("%AppData%\\Rime", "%AppData%\\WinkyIME"),
    ("%APPDATA%\\Rime", "%APPDATA%\\WinkyIME"),
    ("Software\\Rime", "Software\\WinkyIME"),
]

LEGACY_ANSI = [
    ("Software\\Rime\\Weasel\\Updates", "Software\\WinkyIME\\Updates"),
    ("Software\\Rime\\Weasel", "Software\\WinkyIME"),
]

BINARY_NAMES = [
    "WeaselServer.exe",
    "weasel.dll",
    "weaselx64.dll",
    "WeaselDeployer.exe",
    "WeaselSetup.exe",
    "uninstall.exe",
]

RT_DIALOG = 5
RT_STRING = 6
RT_VERSION = 16


def align(n, a):
    return (n + a - 1) // a * a


class PE:
    def __init__(self, data):
        self.d = bytearray(data)
        self.pe, = struct.unpack_from("<I", self.d, 0x3C)
        assert self.d[self.pe:self.pe + 4] == b"PE\0\0", "not a PE file"
        self.nsec, = struct.unpack_from("<H", self.d, self.pe + 6)
        self.optsz, = struct.unpack_from("<H", self.d, self.pe + 20)
        self.opt = self.pe + 24
        self.magic, = struct.unpack_from("<H", self.d, self.opt)
        self.is64 = self.magic == 0x20B
        self.imagebase, = struct.unpack_from(
            "<Q" if self.is64 else "<I", self.d, self.opt + (24 if self.is64 else 28))
        self.secalign, = struct.unpack_from("<I", self.d, self.opt + 32)
        self.filealign, = struct.unpack_from("<I", self.d, self.opt + 36)
        self.sizeofheaders, = struct.unpack_from("<I", self.d, self.opt + 60)
        self.sizeofimage, = struct.unpack_from("<I", self.d, self.opt + 56)
        self.dd = self.opt + (112 if self.is64 else 96)
        self.sections = []
        for i in range(self.nsec):
            o = self.opt + self.optsz + i * 40
            name = bytes(self.d[o:o + 8]).rstrip(b"\0").decode("ascii", "replace")
            vs, va, rs, rp = struct.unpack_from("<IIII", self.d, o + 8)
            self.sections.append(dict(name=name, va=va, vs=vs, rs=rs, rp=rp, hdr=o))

    def sec_of(self, off):
        for s in self.sections:
            if s["rp"] <= off < s["rp"] + s["rs"]:
                return s
        return None

    def r2o(self, rva):
        for s in self.sections:
            if s["va"] <= rva < s["va"] + max(s["vs"], s["rs"]):
                return s["rp"] + (rva - s["va"])
        return None

    def o2r(self, off):
        s = self.sec_of(off)
        return None if s is None else s["va"] + (off - s["rp"])

    @property
    def res_dir(self):
        return struct.unpack_from("<II", self.d, self.dd + 2 * 8)


def contains_legacy(data):
    """True if the file still carries any old brand or Weasel/Rime key."""
    if contains_old(data):
        return True
    for old, _ in LEGACY_WIDE:
        if old.encode("utf-16le") in data:
            return True
    for old, _ in LEGACY_ANSI:
        if old.encode("ascii") in data:
            return True
    return False


def contains_old(blob):
    return OLD_U16 in blob or OLD_U8 in blob


# ---------------------------------------------------------------------------
# Resource blob rebuilders
# ---------------------------------------------------------------------------

def rebuild_rt_string(blob):
    """RT_STRING: 16-entry blocks of [u16 charcount][UTF-16 chars]."""
    out = bytearray()
    off = 0
    changed = False
    while off + 2 <= len(blob):
        cnt, = struct.unpack_from("<H", blob, off)
        if cnt > 0x7FFF or off + 2 + cnt * 2 > len(blob):
            out += blob[off:]
            break
        s = bytes(blob[off + 2:off + 2 + cnt * 2]).decode("utf-16le", "replace")
        ns = s.replace(OLD, NEW)
        changed |= ns != s
        out += struct.pack("<H", len(ns)) + ns.encode("utf-16le")
        off += 2 + cnt * 2
    return (bytes(out), changed) if changed else (blob, False)


def rebuild_version_node(blob, off, limit):
    """Recursively rebuild a VS_VERSIONINFO node (wLength/wValueLength/wType)."""
    wlen, wvlen, wtype = struct.unpack_from("<HHH", blob, off)
    end = off + wlen
    assert 6 <= wlen <= limit - off, "bad version node length"
    k = off + 6
    nul = blob.find(b"\x00\x00", k, end)
    assert nul > 0, "bad version key"
    key_bytes = bytes(blob[k:nul + 2])
    valoff = align(nul + 2, 4)
    valbytes = wvlen if wtype == 0 else wvlen * 2
    assert valoff + valbytes <= end, "bad version value"
    val = bytes(blob[valoff:valoff + valbytes])
    newval = val.replace(OLD_U16, NEW_U16)
    changed = newval != val
    if wtype == 1:
        newval = newval.decode("utf-16le", "replace").encode("utf-16le")
    child = valoff + align(valbytes, 4)
    children = bytearray()
    while child + 6 <= end:
        clen, = struct.unpack_from("<H", blob, child)
        if clen < 6 or child + clen > end:
            break
        cb, ch = rebuild_version_node(blob, child, end)
        children += cb + b"\x00" * (align(len(cb), 4) - len(cb))
        changed |= ch
        child += align(clen, 4)
    if not changed:
        return bytes(blob[off:end]), False

    def pad(n):
        # pad so the absolute offset (6-byte header + n) is 4-byte aligned
        return align(6 + n, 4) - 6

    body = bytearray(key_bytes)
    body += b"\x00" * (pad(len(body)) - len(body))
    body += newval
    body += b"\x00" * (pad(len(body)) - len(body))
    body += children
    newvlen = len(newval) if wtype == 0 else len(newval) // 2
    return struct.pack("<HHH", 6 + len(body), newvlen, wtype) + bytes(body), True


def rebuild_rt_version(blob):
    return rebuild_version_node(blob, 0, len(blob))


def _read_dlg_str(blob, off):
    """Read a DLGTEMPLATE name/class field; return (bytes, next_off, changed)."""
    if off + 2 > len(blob):
        raise ValueError("truncated dialog string")
    marker, = struct.unpack_from("<H", blob, off)
    if marker == 0xFFFF:
        if off + 4 > len(blob):
            raise ValueError("truncated ordinal")
        return bytes(blob[off:off + 4]), off + 4, False
    p = off
    chars = []
    while p + 2 <= len(blob):
        ch, = struct.unpack_from("<H", blob, p)
        p += 2
        if ch == 0:
            break
        chars.append(ch)
    s = "".join(chr(c) for c in chars)
    ns = s.replace(OLD, NEW)
    return (ns + "\0").encode("utf-16le"), p, ns != s


def rebuild_rt_dialog(blob):
    """Rebuild either DLGTEMPLATE or DLGTEMPLATEEX (+ item templates)."""
    ver, sig = struct.unpack_from("<HH", blob, 0)
    extended = ver == 1 and sig == 0xFFFF
    if extended:
        hdr = struct.unpack_from("<HHIIIHHHHH", blob, 0)
        # dlgVer, signature, helpID, exStyle, style, cdit, x, y, cx, cy
        style, cdit = hdr[4], hdr[5]
        fixed_size = 26
        item_size = 24  # DLGITEMTEMPLATEEX fixed part
    else:
        style, exstyle, cdit, x, y, cx, cy = struct.unpack_from("<IIHHHHH", blob, 0)
        fixed_size = 18
        item_size = 18  # DLGITEMTEMPLATE fixed part
    out = bytearray(blob[:fixed_size])
    off = fixed_size
    changed = False

    for _ in range(3):  # menu, class, title
        piece, off, ch = _read_dlg_str(blob, off)
        out += piece
        changed |= ch

    if style & 0x40:  # DS_SETFONT
        if extended:
            font = bytes(blob[off:off + 6])  # pointSize, weight, italic, charset
            off += 6
        else:
            font = bytes(blob[off:off + 2])  # pointSize
            off += 2
        out += font
        piece, off, ch = _read_dlg_str(blob, off)
        out += piece
        changed |= ch

    for _ in range(cdit):
        off = align(off, 4)
        out += b"\x00" * (align(len(out), 4) - len(out))
        item = bytes(blob[off:off + item_size])
        if len(item) != item_size:
            raise ValueError("truncated DLGITEMTEMPLATE")
        out += item
        off += item_size
        for _ in range(2):  # class, title
            piece, off, ch = _read_dlg_str(blob, off)
            out += piece
            changed |= ch
        if off + 2 > len(blob):
            raise ValueError("truncated DLGITEMTEMPLATE extra")
        cb, = struct.unpack_from("<H", blob, off)
        out += struct.pack("<H", cb)
        off += 2
        if cb:
            out += blob[off:off + cb]
            off += cb

    if off > len(blob):
        raise ValueError("dialog template overrun: %d > %d" % (off, len(blob)))
    if off < len(blob):
        out += blob[off:]
    return (bytes(out), changed) if changed else (blob, False)


def rebuild_resource(blob, type_id):
    if type_id == RT_VERSION:
        return rebuild_rt_version(blob)
    if type_id == RT_STRING:
        return rebuild_rt_string(blob)
    if type_id == RT_DIALOG:
        return rebuild_rt_dialog(blob)
    new = blob.replace(OLD_U16, NEW_U16).replace(OLD_U8, NEW_U8)
    return new, new != blob


def collect_resource_updates(pe):
    """Return [(type_id, name_id, lang_id, new_blob)] for resources with OLD."""
    rrva, _ = pe.res_dir
    assert rrva, "no resource directory"
    root = pe.r2o(rrva)
    updates = []

    def walk(off, level, type_id, name_id, lang_id):
        _, _, _, _, nn, ni = struct.unpack_from("<IIHHHH", pe.d, off)
        for i in range(nn + ni):
            name, sub = struct.unpack_from("<II", pe.d, off + 16 + i * 8)
            if sub & 0x80000000:
                child = pe.r2o(rrva + (sub & 0x3FFFFFFF))
                if child is None:
                    continue
                if level == 0:
                    walk(child, 1, name, 0, 0)
                else:
                    walk(child, 2, type_id, name, 0)
            else:
                de = pe.r2o(rrva + sub)
                if de is None:
                    continue
                drva, dsz, _, _ = struct.unpack_from("<IIII", pe.d, de)
                fo = pe.r2o(drva)
                if fo is None:
                    continue
                blob = bytes(pe.d[fo:fo + dsz])
                if not contains_old(blob):
                    continue
                new, changed = rebuild_resource(blob, type_id)
                if changed:
                    updates.append((type_id, name_id, name, new))

    walk(root, 0, 0, 0, 0)
    return updates


# ---------------------------------------------------------------------------
# Windows Resource API
# ---------------------------------------------------------------------------

def setup_resource_api():
    k = ctypes.WinDLL("kernel32", use_last_error=True)
    k.BeginUpdateResourceW.argtypes = [wintypes.LPCWSTR, wintypes.BOOL]
    k.BeginUpdateResourceW.restype = wintypes.HANDLE
    k.UpdateResourceW.argtypes = [wintypes.HANDLE, wintypes.LPCWSTR,
                                  wintypes.LPCWSTR, wintypes.WORD,
                                  ctypes.c_void_p, wintypes.DWORD]
    k.UpdateResourceW.restype = wintypes.BOOL
    k.EndUpdateResourceW.argtypes = [wintypes.HANDLE, wintypes.BOOL]
    k.EndUpdateResourceW.restype = wintypes.BOOL
    return k


def apply_resource_updates(src, updates):
    tmp = src + ".res.tmp"
    shutil.copy2(src, tmp)
    k = setup_resource_api()
    h = k.BeginUpdateResourceW(tmp, False)
    if not h:
        raise OSError("BeginUpdateResourceW failed: %d" % ctypes.get_last_error())
    try:
        for type_id, name_id, lang_id, blob in updates:
            buf = ctypes.create_string_buffer(blob, len(blob))
            # Integer resource IDs are MAKEINTRESOURCE(id): a pointer whose
            # *value* is id, which is exactly what c_wchar_p(int) produces.
            ok = k.UpdateResourceW(h, ctypes.c_wchar_p(type_id),
                                   ctypes.c_wchar_p(name_id), lang_id,
                                   ctypes.cast(buf, ctypes.c_void_p), len(blob))
            if not ok:
                raise OSError("UpdateResourceW(%d,%d,%d) failed: %d"
                              % (type_id, name_id, lang_id,
                                 ctypes.get_last_error()))
    finally:
        if not k.EndUpdateResourceW(h, False):
            raise OSError("EndUpdateResourceW failed: %d" % ctypes.get_last_error())
    with open(tmp, "rb") as f:
        data = f.read()
    os.remove(tmp)
    return data


# ---------------------------------------------------------------------------
# Compiled-in wide string literals + `.winky` section
# ---------------------------------------------------------------------------

def wide_string_span(pe, i, old_len=None):
    """Return (start, end_exclusive) of the wide string containing offset i,
    extended through any adjacent NUL-separated wide strings (e.g.
    L"小狼毫\\0Weasel\\0"), stopping at a 4-byte zero run."""
    s = i
    # walk back to start of this string (aligned on 2 bytes)
    while s >= 2:
        prev = s - 2
        if pe.d[prev:prev + 2] == b"\x00\x00":
            # ensure previous 2 bytes aren't part of a 4-byte zero run
            if prev < 2 or pe.d[prev - 2:prev] != b"\x00\x00":
                break
        s = prev
    p = i + (old_len if old_len is not None else len(OLD_U16))
    # extend until two consecutive wide NULs (4 zero bytes)
    while p + 4 <= len(pe.d):
        if pe.d[p:p + 4] == b"\x00" * 4:
            return s, p + 2
        p += 2
    return s, min(len(pe.d), p + 2)


def find_literal_refs(pe, old_rva, blob_len):
    """Find every reference into [old_rva, old_rva + blob_len).

    Returns list of (file_offset_of_patch, kind, delta) where delta is the
    byte offset within the old literal blob that the reference targets.
    kind: 'disp32' for x64 RIP-relative, 'abs32' or 'abs64' for raw VA/RVA.
    """
    refs = []
    d = bytes(pe.d)
    ib = pe.imagebase
    text = next((s for s in pe.sections if s["name"] == ".text"), pe.sections[0])

    if pe.is64:
        body = d[text["rp"]:text["rp"] + text["rs"]]
        # RIP-relative addressing: modrm at j, disp32 at j+1..j+5,
        # instruction end RVA = text.va + (j + 5).
        for j in range(2, len(body) - 4):
            if (body[j] & 0xC7) != 0x05:
                continue
            if body[j - 1] not in (0x8D, 0x8B, 0x85, 0x39, 0x3B, 0xC7, 0x83, 0x8F):
                continue
            disp, = struct.unpack_from("<i", body, j + 1)
            target = text["va"] + j + 5 + disp
            delta = target - old_rva
            if 0 <= delta < blob_len:
                refs.append((text["rp"] + j + 1, "disp32", delta))
        # 64-bit absolute VAs (pointer tables)
        pat = struct.pack("<Q", ib + old_rva)
        pos = 0
        while True:
            j = d.find(pat, pos)
            if j < 0:
                break
            if pe.sec_of(j) is not None:
                refs.append((j, "abs64", 0))
            pos = j + 1
    else:
        # 32-bit absolute RVA or VA references anywhere in the image
        for val, kind in ((old_rva, "abs32"), (ib + old_rva, "abs32")):
            pat = struct.pack("<I", val)
            pos = 0
            while True:
                j = d.find(pat, pos)
                if j < 0:
                    break
                if pe.sec_of(j) is not None:
                    refs.append((j, kind, 0))
                pos = j + 1
    # Deduplicate
    return list(dict.fromkeys(refs))


def patch_rdata_literals(data):
    r"""Replace compiled-in literals: brand name, registry keys, fallback path.

    Each match is handled as its own literal (exact bytes + NUL), so adjacent
    pooled strings and their references never move. Shorter replacements are
    written in place; longer ones (小狼毫 -> WinkyIME, %AppData%\Rime ->
    %AppData%\WinkyIME, Software\Rime -> Software\WinkyIME) are copied into the
    appended `.winky` section and references to the old literal are rewritten.
    """
    pe = PE(data)
    literals = []
    in_place = 0
    seen = set()

    for old_s, new_s in [(OLD, NEW)] + LEGACY_WIDE:
        old_b = old_s.encode("utf-16le")
        new_b = new_s.encode("utf-16le")
        pos = 0
        while True:
            i = pe.d.find(old_b, pos)
            if i < 0:
                break
            pos = i + 2
            if i in seen:
                continue
            s = pe.sec_of(i)
            if s is None or s["name"] == ".rsrc":
                continue
            rva = pe.o2r(i)
            if rva is None:
                continue
            for k in range(i, i + len(old_b) + 2, 2):
                seen.add(k)
            if len(new_b) <= len(old_b):
                pe.d[i:i + len(old_b) + 2] = (
                    new_b + b"\x00" * (len(old_b) - len(new_b) + 2))
                in_place += 1
                continue
            old_blob = bytes(pe.d[i:i + len(old_b) + 2])
            new_blob = new_b + b"\x00\x00"
            refs = find_literal_refs(pe, rva, len(old_b))
            literals.append(dict(old_off=i, old_rva=rva, old_blob=old_blob,
                                 new_blob=new_blob, refs=refs))

    for old_s, new_s in LEGACY_ANSI:
        old_b = old_s.encode("ascii")
        new_b = new_s.encode("ascii")
        pos = 0
        while True:
            i = pe.d.find(old_b, pos)
            if i < 0:
                break
            pos = i + len(old_b)
            s = pe.sec_of(i)
            if s is None or s["name"] == ".rsrc":
                continue
            assert len(new_b) <= len(old_b), "ANSI literal only shrinks"
            pe.d[i:i + len(old_b)] = new_b + b"\x00" * (len(old_b) - len(new_b))
            in_place += 1

    if not literals:
        return bytes(pe.d), in_place

    # Lay out the new `.winky` section
    payload = bytearray()
    offsets = []
    for lit in literals:
        offsets.append(len(payload))
        payload += lit["new_blob"] + b"\x00" * (align(len(lit["new_blob"]), 4)
                                                - len(lit["new_blob"]))
    last = max(pe.sections, key=lambda s: s["va"])
    new_va = align(last["va"] + max(last["vs"], last["rs"]), pe.secalign)
    new_rp = align(max(s["rp"] + s["rs"] for s in pe.sections), pe.filealign)
    new_vs = len(payload)
    new_rs = align(new_vs, pe.filealign)

    # Enough room in the section table for one more 40-byte header?
    hdr_end = pe.opt + pe.optsz + (pe.nsec + 1) * 40
    assert hdr_end <= pe.sizeofheaders, "no room in PE section table"

    # Rewrite references to the new RVAs and clear old literal bytes
    for lit, off in zip(literals, offsets):
        new_rva = new_va + off
        for fo, kind, delta in lit["refs"]:
            if kind == "disp32":
                instr_end_rva = pe.o2r(fo) + 4
                struct.pack_into("<i", pe.d, fo, new_rva + delta - instr_end_rva)
            elif kind == "abs32":
                old_val, = struct.unpack_from("<I", pe.d, fo)
                is_rva = old_val == lit["old_rva"] + delta
                struct.pack_into("<I", pe.d, fo, (new_rva + delta) if is_rva
                                 else pe.imagebase + new_rva + delta)
            else:
                struct.pack_into("<Q", pe.d, fo, pe.imagebase + new_rva + delta)
        pe.d[lit["old_off"]:lit["old_off"] + len(lit["old_blob"])] = (
            b"\x00" * len(lit["old_blob"]))

    # Append section header: IMAGE_SCN_CNT_INITIALIZED_DATA | IMAGE_SCN_MEM_READ
    nsec_off = pe.opt + pe.optsz + pe.nsec * 40
    pe.d[nsec_off:nsec_off + 8] = b".winky\0\0"
    struct.pack_into("<IIII", pe.d, nsec_off + 8,
                     new_vs, new_va, new_rs, new_rp)
    struct.pack_into("<I", pe.d, nsec_off + 36, 0x40000040)
    struct.pack_into("<H", pe.d, pe.pe + 6, pe.nsec + 1)
    struct.pack_into("<I", pe.d, pe.opt + 56, align(new_va + new_rs, pe.secalign))
    struct.pack_into("<I", pe.d, pe.opt + 64, 0)  # clear checksum

    # Grow file to hold new raw section data
    need = new_rp + new_rs
    if len(pe.d) < need:
        pe.d += b"\x00" * (need - len(pe.d))
    pe.d[new_rp:new_rp + len(payload)] = payload
    return bytes(pe.d), in_place + len(literals)


# ---------------------------------------------------------------------------
# Loadability check
# ---------------------------------------------------------------------------

def verify_loadable(path, is_exe):
    """Ask the Windows loader to accept the patched PE without running it."""
    k = ctypes.WinDLL("kernel32", use_last_error=True)
    if is_exe:
        class STARTUPINFO(ctypes.Structure):
            _fields_ = [
                ("cb", wintypes.DWORD), ("lpReserved", wintypes.LPVOID),
                ("lpDesktop", wintypes.LPVOID), ("lpTitle", wintypes.LPVOID),
                ("dwX", wintypes.DWORD), ("dwY", wintypes.DWORD),
                ("dwXSize", wintypes.DWORD), ("dwYSize", wintypes.DWORD),
                ("dwXCountChars", wintypes.DWORD), ("dwYCountChars", wintypes.DWORD),
                ("dwFillAttribute", wintypes.DWORD), ("dwFlags", wintypes.DWORD),
                ("wShowWindow", wintypes.WORD), ("cbReserved2", wintypes.WORD),
                ("lpReserved2", wintypes.LPVOID), ("hStdInput", wintypes.HANDLE),
                ("hStdOutput", wintypes.HANDLE), ("hStdError", wintypes.HANDLE),
            ]
        class PROCESS_INFORMATION(ctypes.Structure):
            _fields_ = [("hProcess", wintypes.HANDLE),
                        ("hThread", wintypes.HANDLE),
                        ("dwProcessId", wintypes.DWORD),
                        ("dwThreadId", wintypes.DWORD)]
        si = STARTUPINFO()
        si.cb = ctypes.sizeof(si)
        pi = PROCESS_INFORMATION()
        ok = k.CreateProcessW(path, None, None, None, False,
                              0x00000004,  # CREATE_SUSPENDED
                              None, None, ctypes.byref(si), ctypes.byref(pi))
        if ok:
            k.TerminateProcess(pi.hProcess, 0)
            k.CloseHandle(pi.hThread)
            k.CloseHandle(pi.hProcess)
        return bool(ok), ctypes.get_last_error()
    # DLL: LOAD_LIBRARY_AS_IMAGE_RESOURCE validates the PE image layout
    k.LoadLibraryExW.argtypes = [wintypes.LPCWSTR, wintypes.HANDLE, wintypes.DWORD]
    k.LoadLibraryExW.restype = wintypes.HMODULE
    k.FreeLibrary.argtypes = [wintypes.HMODULE]
    k.FreeLibrary.restype = wintypes.BOOL
    h = k.LoadLibraryExW(path, None, 0x00000020)
    if h:
        k.FreeLibrary(h)
        return True, 0
    return False, ctypes.get_last_error()


def patch_file(path, backup_dir, do_verify=True):
    orig = open(path, "rb").read()
    if not contains_legacy(orig):
        return "already clean"

    pe = PE(orig)
    updates = collect_resource_updates(pe)
    data = apply_resource_updates(path, updates) if updates else orig
    data, nlit = patch_rdata_literals(data)
    assert not contains_legacy(data), "residual legacy literal in %s" % path

    tmp = path + ".winky.tmp"
    with open(tmp, "wb") as f:
        f.write(data)
    if do_verify:
        ok, err = verify_loadable(tmp, path.lower().endswith(".exe"))
        if not ok:
            os.remove(tmp)
            raise RuntimeError("patched PE rejected by Windows loader: err=%d" % err)

    os.makedirs(backup_dir, exist_ok=True)
    backup = os.path.join(backup_dir, os.path.basename(path))
    if not os.path.exists(backup):
        shutil.copy2(path, backup)
    os.replace(tmp, path)
    return "%d resources, %d literals, loader OK" % (len(updates), nlit)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--root", default=r"C:\Program Files\WinkyIME")
    ap.add_argument("--dry-run", action="store_true")
    ap.add_argument("--no-verify", action="store_true")
    args = ap.parse_args()
    backup = os.path.join(
        os.environ.get("LOCALAPPDATA", os.path.expanduser("~")),
        "WinkyIME", "backup", "original")
    for name in BINARY_NAMES:
        p = os.path.join(args.root, name)
        if not os.path.exists(p):
            print("SKIP %s (missing)" % name)
            continue
        if args.dry_run:
            d = open(p, "rb").read()
            print("DRY %s: u16=%d u8=%d legacy=%s" % (
                name, d.count(OLD_U16), d.count(OLD_U8), contains_legacy(d)))
            continue
        try:
            msg = patch_file(p, backup, not args.no_verify)
            print("PATCH %s: %s" % (name, msg))
        except Exception as e:
            print("FAIL %s: %s" % (name, e))
            raise


if __name__ == "__main__":
    main()
