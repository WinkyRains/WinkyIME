#!/usr/bin/env python3
"""Assemble a single-file installer for WinkyIME.

Layout of the produced exe (see shell/src/SetupStub.cs):
    [stub exe] [payload zip] [b"WINKYIM1"] [int64 zip length, little-endian]

The stub extracts the zip to %TEMP%\\WinkyIME\\bundle and runs
program\\WinkyIME.exe --setup --payload <bundle>.

Usage:
    python scripts/build-setup.py [--version 1.0.1] [--payload dist/payload]
                                 [--out dist/WinkyIME-v1.0.1-Setup.exe]
"""

import argparse
import os
import shutil
import struct
import subprocess
import sys
import tempfile
import zipfile
from pathlib import Path

REPO = Path(__file__).resolve().parent.parent
MAGIC = b"WINKYIM1"
STUB_SRC = REPO / "shell" / "src" / "SetupStub.cs"
STUB_EXE = REPO / "shell" / "build" / "WinkyIME-SetupStub.exe"
STUB_ICON = REPO / "icons" / "winky-tray.ico"
CSC = Path(os.environ.get("WINDIR", r"C:\Windows")) / "Microsoft.NET" / "Framework64" / "v4.0.30319" / "csc.exe"


def build_stub():
    STUB_EXE.parent.mkdir(parents=True, exist_ok=True)
    cmd = [
        str(CSC), "/nologo", "/target:winexe", "/platform:x64", "/optimize+",
        "/codepage:65001",
        "/win32icon:" + str(STUB_ICON),
        "/out:" + str(STUB_EXE),
        "/r:System.dll", "/r:System.Core.dll", "/r:System.Drawing.dll",
        "/r:System.Windows.Forms.dll",
        "/r:System.IO.Compression.dll", "/r:System.IO.Compression.FileSystem.dll",
        str(STUB_SRC),
    ]
    r = subprocess.run(cmd, capture_output=True)
    if r.returncode != 0:
        sys.stderr.write(r.stdout.decode("utf-8", "replace"))
        sys.stderr.write(r.stderr.decode("utf-8", "replace"))
        raise SystemExit("csc failed (%d)" % r.returncode)
    print("[setup] stub built: %s (%d bytes)" % (STUB_EXE, STUB_EXE.stat().st_size))


def pack_payload(payload: Path, zip_path: Path):
    files = 0
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as zf:
        for root, dirs, names in os.walk(payload):
            dirs.sort()
            names.sort()
            for name in names:
                full = Path(root) / name
                rel = full.relative_to(payload).as_posix()
                zf.write(full, rel)
                files += 1
    print("[setup] payload packed: %d files, %d bytes" % (files, zip_path.stat().st_size))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--version", default="1.0.1")
    ap.add_argument("--payload", default=str(REPO / "dist" / "payload"))
    ap.add_argument("--out", default="")
    args = ap.parse_args()

    payload = Path(args.payload)
    if not (payload / "program" / "WinkyIME.exe").exists():
        raise SystemExit("payload not found: %s (run scripts/build-payload.ps1 first)" % payload)
    out = Path(args.out) if args.out else REPO / "dist" / ("WinkyIME-v%s-Setup.exe" % args.version)
    out.parent.mkdir(parents=True, exist_ok=True)

    build_stub()

    tmp = Path(tempfile.gettempdir()) / "winkyime-payload.zip"
    if tmp.exists():
        tmp.unlink()
    try:
        pack_payload(payload, tmp)
        stub = STUB_EXE.read_bytes()
        with open(out, "wb") as f:
            f.write(stub)
            with open(tmp, "rb") as z:
                shutil.copyfileobj(z, f, 1024 * 1024)
            f.write(MAGIC)
            f.write(struct.pack("<q", tmp.stat().st_size))
    finally:
        try:
            tmp.unlink()
        except OSError:
            pass

    print("[setup] wrote %s (%d bytes)" % (out, out.stat().st_size))


if __name__ == "__main__":
    main()
