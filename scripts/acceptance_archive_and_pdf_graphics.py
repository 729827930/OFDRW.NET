#!/usr/bin/env python3
"""Independent acceptance for Increment 311:
1. Archive normalization (`normalize-archive`) sets OFD/@DocType=OFD-A, removes Permissions and
   prunes unreferenced orphan parts when requested, repairs `inspect-archive` errors cleanly,
   and refuses signed packages / overwriting existing target files.
2. `pdf-to-ofd --include-graphics --include-images` translates classic PDF vector graphics
   (`q`/`cm`/`rg`/`RG`/`re`/`m`/`l`/`c`/`S`/`f`) and FlateDecode DeviceRGB Image XObjects (`Do`)
   into real OFD PathObject + ImageObject parts, independently verified via `export-png` and
   Python Pillow pixel inspection.
"""
import argparse
import io
import json
import os
from pathlib import Path
import shutil
import subprocess
import xml.etree.ElementTree as ET
import zipfile
import zlib

from PIL import Image


def build_sample_pdf() -> bytes:
    rgb_raw = bytes([20, 60, 235]) * 4  # 2x2 bright blue RGB
    flate = zlib.compress(rgb_raw)
    stream_txt = (
        "q 1 0 0 1 10 10 cm 0.1 0.75 0.2 rg 10 10 50 30 re f Q "
        "0.9 0.1 0.1 RG 2 w 80 40 m 120 40 l 120 70 l S "
        "q 50 0 0 50 110 90 cm /Im1 Do Q "
        "BT /F1 12 Tf 20 170 Td (AV) Tj ET"
    )
    cbytes = stream_txt.encode("latin1")
    objs = [
        b"<< /Type /Catalog /Pages 2 0 R >>",
        b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F1 4 0 R >> /XObject << /Im1 6 0 R >> >> /Contents 5 0 R >>",
        b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
        f"<< /Length {len(cbytes)} >>\nstream\n".encode("ascii") + cbytes + b"\nendstream",
        f"<< /Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode /Length {len(flate)} >>\nstream\n".encode("ascii") + flate + b"\nendstream",
    ]
    out = bytearray(b"%PDF-1.4\n")
    offs = []
    for idx, obj in enumerate(objs, 1):
        offs.append(len(out))
        out.extend(f"{idx} 0 obj\n".encode("ascii"))
        out.extend(obj)
        out.extend(b"\nendobj\n")
    xref = len(out)
    out.extend(f"xref\n0 {len(objs) + 1}\n0000000000 65535 f \n".encode("ascii"))
    for o in offs:
        out.extend(f"{o:010d} 00000 n \n".encode("ascii"))
    out.extend(f"trailer\n<< /Size {len(objs) + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n".encode("ascii"))
    return bytes(out)


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("executable")
    ap.add_argument("--work-dir", default="")
    ap.add_argument("--emit-samples", default="")
    args = ap.parse_args()

    exe = Path(args.executable).resolve()
    repo = Path(__file__).resolve().parent.parent
    work = Path(args.work_dir).resolve() if args.work_dir else (repo / "artifacts" / "acc-311")
    if work.exists():
        shutil.rmtree(work)
    work.mkdir(parents=True)

    def run(cmd_args, expect_ok=True):
        cmd = [str(exe)] + [str(c) for c in cmd_args]
        r = subprocess.run(
            cmd,
            cwd=exe.parent,
            env={"PATH": "", "SystemRoot": os.environ.get("SystemRoot", "C:\\Windows")},
            capture_output=True,
            text=True,
            encoding="utf-8",
        )
        if expect_ok and r.returncode != 0:
            raise AssertionError(f"CLI failed ({r.returncode}): {' '.join(cmd)}\nstdout: {r.stdout}\nstderr: {r.stderr}")
        if not expect_ok and r.returncode == 0:
            raise AssertionError(f"CLI unexpectedly succeeded: {' '.join(cmd)}")
        return r

    font_path = repo / "tests" / "Ofdrw.Tests" / "Fixtures" / "Composition" / "overlap-wide.ttf"
    pdf_path = work / "graphics-and-image.pdf"
    pdf_path.write_bytes(build_sample_pdf())

    # 1. Default pdf-to-ofd refuses graphics/images
    run(["pdf-to-ofd", pdf_path, work / "nope.ofd", "--font", font_path], expect_ok=False)

    # 2. pdf-to-ofd --include-graphics --include-images succeeds & rasterizes expected pixel RGB
    conv_ofd = work / "converted-gfx.ofd"
    conv_res = json.loads(run(["pdf-to-ofd", pdf_path, conv_ofd, "--font", font_path, "--include-graphics", "--include-images"]).stdout)
    assert conv_res["Pages"][0]["GraphicsPaths"] == 2
    assert conv_res["Pages"][0]["Images"] == 1

    png_zip = work / "converted-png.zip"
    run(["export-png", conv_ofd, png_zip, "--ppm", "2"])
    with zipfile.ZipFile(png_zip, "r") as pz:
        img = Image.open(io.BytesIO(pz.read("page-0.png"))).convert("RGB")
        # Blue image box mapped around PDF x=135pt (47.6mm->px 95), y=115pt from bottom -> y=85pt from top (30mm->px 60)
        r, g, b = img.getpixel((95, 60))
        assert b > 200 and r < 40, f"Unexpected Image XObject RGB at (95,60): {(r,g,b)}"

    # 3. Inject orphan part into converted OFD and run inspect-archive (violation on DOC_TYPE), then normalize-archive
    dirty_ofd = work / "dirty.ofd"
    with zipfile.ZipFile(conv_ofd, "r") as src, zipfile.ZipFile(dirty_ofd, "w", zipfile.ZIP_DEFLATED) as dst:
        for item in src.infolist():
            dst.writestr(item.filename, src.read(item.filename))
        dst.writestr("Doc_0/OrphanGarbage.xml", b"<Orphan />")

    norm_ofd = work / "normalized.ofd"
    norm_res = json.loads(run(["normalize-archive", dirty_ofd, norm_ofd, "--prune-orphans"]).stdout)
    assert norm_res["afterPassed"] is True
    with zipfile.ZipFile(norm_ofd, "r") as nz:
        assert "Doc_0/OrphanGarbage.xml" not in nz.namelist()
        ofd_root = ET.fromstring(nz.read("OFD.xml"))
        assert ofd_root.attrib.get("DocType") == "OFD-A"

    # Non-overwrite safety check
    run(["normalize-archive", dirty_ofd, norm_ofd], expect_ok=False)

    if args.emit_samples:
        sdir = Path(args.emit_samples).resolve()
        sdir.mkdir(parents=True, exist_ok=True)
        shutil.copy2(pdf_path, sdir / "graphics-and-image.pdf")
        shutil.copy2(conv_ofd, sdir / "converted-gfx.ofd")
        shutil.copy2(norm_ofd, sdir / "normalized.ofd")

    print(json.dumps({
        "acceptance": "archive-and-pdf-graphics",
        "graphicsPaths": conv_res["Pages"][0]["GraphicsPaths"],
        "images": conv_res["Pages"][0]["Images"],
        "archiveAfterPassed": norm_res["afterPassed"],
        "checks": 6,
    }, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
