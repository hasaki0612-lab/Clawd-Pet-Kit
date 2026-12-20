#!/usr/bin/env python3
# SPDX-License-Identifier: MIT-0
"""
Zero-dependency desktop pet validator & packager (Python 3.8+ stdlib only; no Pillow needed).
Validates a local transparent 1536x2288 (8x11, 192x208/cell) Pet v2 PNG atlas and packages:
  - clawd-chatgpt-dot-v2.zip (ChatGPT Work / Dot v2)
  - clawd-antigravity-wlaeg-v3.zip (Wlaeg Antigravity Pet v3, Row 8 rebased cleanly if needed)
"""
from __future__ import annotations
import argparse
import base64
import json
import re
import shutil
import struct
import tempfile
import zipfile
import zlib
from pathlib import Path

W, H = 192, 208
COLS, ROWS = 8, 11
ATLAS_W, ATLAS_H = COLS * W, ROWS * H  # 1536 x 2288
COUNTS = (6, 8, 8, 4, 5, 8, 6, 6, 6, 8, 8)
MAX_BYTES = 20 * 1024 * 1024
WINDOWS_RESERVED = {
    "con", "prn", "aux", "nul",
    *(f"com{i}" for i in range(1, 10)),
    *(f"lpt{i}" for i in range(1, 10)),
}


def _paeth(a: int, b: int, c: int) -> int:
    p = a + b - c
    pa = abs(p - a)
    pb = abs(p - b)
    pc = abs(p - c)
    if pa <= pb and pa <= pc:
        return a
    return b if pb <= pc else c


def read_png_rgba(path: Path) -> tuple[int, int, bytearray]:
    """Pure-Python PNG reader supporting 8-bit RGBA (color_type=6) and indexed/RGB+tRNS."""
    data = path.read_bytes()
    if len(data) > MAX_BYTES:
        raise ValueError("PNG exceeds 20 MiB")
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError("Not a valid PNG file")

    pos = 8
    width = height = bit_depth = color_type = interlace = 0
    idat_parts = []
    plte = None
    trns = None
    has_actl = False

    while pos + 8 <= len(data):
        length, ctype = struct.unpack(">I4s", data[pos:pos + 8])
        cdata = data[pos + 8:pos + 8 + length]
        pos += 12 + length
        if ctype == b"IHDR":
            width, height, bit_depth, color_type, _, _, interlace = struct.unpack(">IIBBBBB", cdata)
        elif ctype == b"acTL":
            has_actl = True
        elif ctype == b"PLTE":
            plte = cdata
        elif ctype == b"tRNS":
            trns = cdata
        elif ctype == b"IDAT":
            idat_parts.append(cdata)
        elif ctype == b"IEND":
            break

    if has_actl:
        raise ValueError("Animated PNG (APNG) is not allowed; expected single-frame 1536x2288 PNG")
    if (width, height) != (ATLAS_W, ATLAS_H):
        raise ValueError(f"Expected 1536x2288 PNG, got {width}x{height}")
    if interlace != 0:
        raise ValueError("Interlaced PNG is not supported by pure-Python packager; save as non-interlaced RGBA PNG")
    if bit_depth != 8:
        raise ValueError(f"Expected 8-bit PNG, got {bit_depth}-bit")
    if color_type not in (3, 6) and not (color_type == 2 and trns is not None):
        raise ValueError("Expected transparent PNG (RGBA or palette/RGB with transparency)")
    if color_type == 3 and trns is None:
        raise ValueError("Indexed PNG must include transparency (tRNS chunk)")

    bpp = 4 if color_type == 6 else (3 if color_type == 2 else 1)
    stride = width * bpp
    raw = zlib.decompress(b"".join(idat_parts))
    if len(raw) < height * (stride + 1):
        raise ValueError("Corrupted or truncated PNG image data")

    recon = bytearray(height * stride)
    in_pos = 0
    for y in range(height):
        flt = raw[in_pos]
        in_pos += 1
        row_start = y * stride
        if flt == 0:
            recon[row_start:row_start + stride] = raw[in_pos:in_pos + stride]
            in_pos += stride
            continue
        prev_start = (y - 1) * stride
        for x in range(stride):
            val = raw[in_pos + x]
            a = recon[row_start + x - bpp] if x >= bpp else 0
            b = recon[prev_start + x] if y > 0 else 0
            c = recon[prev_start + x - bpp] if (y > 0 and x >= bpp) else 0
            if flt == 1:
                recon[row_start + x] = (val + a) & 0xFF
            elif flt == 2:
                recon[row_start + x] = (val + b) & 0xFF
            elif flt == 3:
                recon[row_start + x] = (val + ((a + b) >> 1)) & 0xFF
            elif flt == 4:
                recon[row_start + x] = (val + _paeth(a, b, c)) & 0xFF
            else:
                raise ValueError(f"Unsupported PNG filter type {flt}")
        in_pos += stride

    if color_type == 6:
        return width, height, recon

    rgba = bytearray(width * height * 4)
    if color_type == 3:
        if plte is None:
            raise ValueError("Indexed PNG missing PLTE")
        for i, idx in enumerate(recon):
            p = idx * 3
            rgba[i * 4] = plte[p]
            rgba[i * 4 + 1] = plte[p + 1]
            rgba[i * 4 + 2] = plte[p + 2]
            rgba[i * 4 + 3] = trns[idx] if idx < len(trns) else 255
        return width, height, rgba

    # color_type == 2 with tRNS
    tr, tg, tb = struct.unpack(">HHH", trns[:6])
    for i in range(width * height):
        r, g, b = recon[i * 3], recon[i * 3 + 1], recon[i * 3 + 2]
        rgba[i * 4:i * 4 + 4] = bytes((r, g, b, 0 if (r == tr and g == tg and b == tb) else 255))
    return width, height, rgba


def write_png_rgba(path: Path, width: int, height: int, rgba: bytearray) -> None:
    def chunk(tag: bytes, payload: bytes) -> bytes:
        crc = zlib.crc32(tag + payload) & 0xFFFFFFFF
        return struct.pack(">I", len(payload)) + tag + payload + struct.pack(">I", crc)

    stride = width * 4
    raw = bytearray()
    for y in range(height):
        raw.append(0)
        raw.extend(rgba[y * stride:(y + 1) * stride])
    ihdr = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    idat = zlib.compress(bytes(raw), level=6)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", idat) + chunk(b"IEND", b""))


def cell_occupied(rgba: bytearray, r: int, c: int) -> bool:
    x0, y0 = c * W, r * H
    for y in range(y0, y0 + H):
        base = (y * ATLAS_W + x0) * 4
        for x in range(W):
            if rgba[base + x * 4 + 3] > 0:
                return True
    return False


def clear_cell(rgba: bytearray, r: int, c: int) -> None:
    x0, y0 = c * W, r * H
    zeros = bytes(W * 4)
    for y in range(y0, y0 + H):
        base = (y * ATLAS_W + x0) * 4
        rgba[base:base + W * 4] = zeros


def copy_cell(src: bytearray, dst: bytearray, sr: int, sc: int, dr: int, dc: int) -> None:
    sx0, sy0 = sc * W, sr * H
    dx0, dy0 = dc * W, dr * H
    for dy in range(H):
        sbase = ((sy0 + dy) * ATLAS_W + sx0) * 4
        dbase = ((dy0 + dy) * ATLAS_W + dx0) * 4
        dst[dbase:dbase + W * 4] = src[sbase:sbase + W * 4]


def validate_atlas(path: Path, neutral_optional: bool = True) -> bytearray:
    _, _, rgba = read_png_rgba(path)
    for r, n in enumerate(COUNTS):
        for c in range(COLS):
            occ = cell_occupied(rgba, r, c)
            if neutral_optional and (r, c) == (0, 6):
                continue
            if occ != (c < n):
                raise ValueError(f"Unexpected cell occupancy at row {r}, col {c} (occupied={occ}, expected={c < n})")
    return rgba


def main() -> None:
    p = argparse.ArgumentParser(description="Validate a 1536x2288 v2 pet atlas and build Dot v2 + Wlaeg v3 ZIPs.")
    p.add_argument("--atlas", required=True, type=Path, help="Input transparent 1536x2288 PNG (Dot v2 layout)")
    p.add_argument("--wlaeg-atlas", type=Path, default=None, help="Optional pre-authored Wlaeg v3 1536x2288 PNG (Row 8 = ready celebration)")
    p.add_argument("--out", required=True, type=Path, help="New output directory (must not exist)")
    p.add_argument("--id", required=True, help="Portable lowercase pet id (e.g. clawd)")
    p.add_argument("--name", required=True, help="Display name (e.g. Clawd)")
    p.add_argument("--description", default="Animated coding companion", help="Short description")
    p.add_argument("--accent", default="#D87656", help="Hex theme color")
    a = p.parse_args()

    if not re.fullmatch(r"[a-z0-9][a-z0-9_-]{0,47}", a.id) or a.id.lower() in WINDOWS_RESERVED:
        p.error("Invalid portable pet id")
    if not re.fullmatch(r"#[0-9a-fA-F]{6}", a.accent):
        p.error("Invalid hex accent color")
    if not a.name.strip() or len(a.name) > 80 or len(a.description) > 512:
        p.error("Invalid name or description length")
    if a.out.exists() or a.out.is_symlink():
        p.error("Output directory already exists; choose a new path")

    try:
        dot_rgba = validate_atlas(a.atlas, neutral_optional=True)

        if a.wlaeg_atlas is not None:
            wlaeg_rgba = validate_atlas(a.wlaeg_atlas, neutral_optional=False)
        else:
            # Rebase Row 8 from Row 4 (jump 5f) + Row 0[0] (clean idle landing) and clear optional Dot (0,6)
            wlaeg_rgba = bytearray(dot_rgba)
            clear_cell(wlaeg_rgba, 0, 6)
            for c in range(6):
                if c < 5:
                    copy_cell(dot_rgba, wlaeg_rgba, 4, c, 8, c)
                else:
                    copy_cell(dot_rgba, wlaeg_rgba, 0, 0, 8, c)

        with tempfile.TemporaryDirectory(prefix="clawd-pack-") as tmp:
            stage = Path(tmp)
            wlaeg_png = stage / "spritesheet.png"
            write_png_rgba(wlaeg_png, ATLAS_W, ATLAS_H, wlaeg_rgba)
            validate_atlas(wlaeg_png, neutral_optional=False)

            dot_manifest = {
                "id": a.id,
                "displayName": a.name,
                "description": a.description,
                "spriteVersionNumber": 2,
                "themeColor": a.accent,
                "spritesheetPath": "atlas.png",
            }
            wlaeg_manifest = {
                "id": a.id,
                "displayName": a.name,
                "description": a.description,
                "spriteVersionNumber": 3,
                "themeColor": a.accent,
                "spritesheetPath": "spritesheet.png",
            }

            dot_zip = stage / f"{a.id}-chatgpt-dot-v2.zip"
            with zipfile.ZipFile(dot_zip, "w", zipfile.ZIP_DEFLATED) as z:
                z.writestr(f"{a.id}/pet.json", json.dumps(dot_manifest, ensure_ascii=False, indent=2) + "\n")
                z.write(a.atlas, f"{a.id}/atlas.png")
            with zipfile.ZipFile(dot_zip) as z:
                if z.testzip():
                    raise ValueError("Dot ZIP integrity check failed")

            wlaeg_zip = stage / f"{a.id}-antigravity-wlaeg-v3.zip"
            with zipfile.ZipFile(wlaeg_zip, "w", zipfile.ZIP_DEFLATED) as z:
                z.writestr(f"{a.id}/pet.json", json.dumps(wlaeg_manifest, ensure_ascii=False, indent=2) + "\n")
                z.write(wlaeg_png, f"{a.id}/spritesheet.png")
            with zipfile.ZipFile(wlaeg_zip) as z:
                if z.testzip():
                    raise ValueError("Wlaeg ZIP integrity check failed")

            # Also build DeepSeek Harness Cordis Plugin ZIP if template exists beside repo
            dsh_zip = None
            repo_root = Path(__file__).resolve().parents[4]
            dsh_tpl = repo_root / "templates" / "deepseek-harness"
            if dsh_tpl.is_dir() and (dsh_tpl / "client.js").is_file():
                b64 = base64.b64encode(wlaeg_png.read_bytes()).decode("ascii")
                data_url = f"data:image/png;base64,{b64}"
                csrc = (dsh_tpl / "client.js").read_text(encoding="utf-8")
                csrc = csrc.replace("/*__ATLAS_DATA_URL_PLACEHOLDER__*/ null", json.dumps(data_url), 1)
                dsh_zip = stage / f"{a.id}-deepseek-harness-plugin.zip"
                with zipfile.ZipFile(dsh_zip, "w", zipfile.ZIP_DEFLATED) as z:
                    for p_item in sorted(dsh_tpl.rglob("*")):
                        if p_item.is_file():
                            rel = p_item.relative_to(dsh_tpl).as_posix()
                            if rel == "client.js":
                                z.writestr(f"{a.id}-pet/{rel}", csrc)
                            else:
                                z.write(p_item, f"{a.id}-pet/{rel}")
                with zipfile.ZipFile(dsh_zip) as z:
                    if z.testzip():
                        raise ValueError("DeepSeek Harness ZIP integrity check failed")

            a.out.mkdir(parents=True)
            shutil.copyfile(dot_zip, a.out / dot_zip.name)
            shutil.copyfile(wlaeg_zip, a.out / wlaeg_zip.name)
            outputs = [str(a.out / dot_zip.name), str(a.out / wlaeg_zip.name)]
            if dsh_zip is not None:
                shutil.copyfile(dsh_zip, a.out / dsh_zip.name)
                outputs.append(str(a.out / dsh_zip.name))
            print("OK: created " + ", ".join(outputs))
    except (OSError, ValueError) as exc:
        p.exit(2, f"Validation/packaging error: {exc}\n")


if __name__ == "__main__":
    main()
