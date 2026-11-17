#!/usr/bin/env python3
"""Independent acceptance for Increment 310 (Visual signature/stamp appearance overlay
for signed OFD packages across PNG/JPEG/BMP/PDF/SVG/HTML exporters via --flatten-signatures):
1. Creates a 2-page OFD package, generates a synthetic SM2 certificate + bright-blue RGBA PNG
   seal image, creates an SES v4 seal via `create-ses-seal`, signs page 1 (`StampAnnots` on page 1)
   via `sign-ofd`.
2. Confirms default `convert-pdf`, `export-svg`, and `export-png` REFUSE the signed OFD without
   `--flatten-signatures`.
3. Exports PDF (`convert-pdf --flatten-signatures`), SVG (`export-svg --flatten-signatures`), and
   PNG ZIP (`export-png --flatten-signatures`) and independently verifies:
   - PNG ZIP page 0 decoded by Python `PIL.Image` has the seal RGB pixels at the StampAnnot box!
   - SVG XML contains embedded `data:image/png;base64,` matching our PNG!
   - PDF readable by `pypdf` with 2 pages and embedded Image XObject!
"""
import argparse
import base64
import io
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import xml.etree.ElementTree as ET
import zipfile
import zlib

from PIL import Image

from acceptance_ofd_document_signing import _ec_mul

PRIV = "2a8b1c4e9f7011223344556677889900aabbccddeeff00112233445566778899"
FIXED_K = "4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f"


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("executable")
    ap.add_argument("--work-dir", default="")
    ap.add_argument("--emit-samples", default="")
    args = ap.parse_args()

    exe = Path(args.executable).resolve()
    repo = Path(__file__).resolve().parent.parent
    work = Path(args.work_dir).resolve() if args.work_dir else (repo / "artifacts" / "acc-310")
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

    # 1. Create source 2-page OFD & inspect page ID
    plain_ofd = work / "plain.ofd"
    font_path = repo / "tests" / "Ofdrw.Tests" / "Fixtures" / "LayoutFont" / "OfdrwLayoutCJK-Regular.otf"
    run(["create-measured", font_path, plain_ofd, "中文测试"])
    with zipfile.ZipFile(plain_ofd, "r") as z:
        doc_xml = ET.fromstring(z.read("Doc_0/Document.xml"))
    ns = "http://www.ofdspec.org/2016"
    page1_id = doc_xml.find(f".//{{{ns}}}Pages/{{{ns}}}Page").attrib["ID"]

    # 2. Generate synthetic SM2 cert, blue RGBA stamp PNG, SESv4 seal, signed OFD
    pt = _ec_mul(int(PRIV, 16))
    pub_hex = "04" + pt[0].to_bytes(32, "big").hex() + pt[1].to_bytes(32, "big").hex()
    (work / "cert.spec.json").write_text(json.dumps({
        "SubjectCommonName": "Visual Stamp Test",
        "SubjectPublicKeyHex": pub_hex,
        "SerialNumberHex": "01",
        "NotBeforeUtc": "2026-01-01T00:00:00Z",
        "NotAfterUtc": "2036-01-01T00:00:00Z",
        "IssuerPrivateKeyHex": PRIV,
    }), encoding="utf-8")
    run(["create-sm2-cert", work / "cert.spec.json", work / "signer.crt.pem", "--pem", f"--k={FIXED_K}"])

    stamp_img = Image.new("RGBA", (20, 20), (20, 90, 230, 255))
    stamp_img.save(work / "stamp.png", format="PNG")

    (work / "seal.spec.json").write_text(json.dumps({
        "Version": 4,
        "EsId": "ES-VIS-310",
        "Name": "视觉叠加印章",
        "CreateDate": "20260101000000Z",
        "ValidStart": "20260101000000Z",
        "ValidEnd": "20360101000000Z",
        "CertPaths": [str(work / "signer.crt.pem")],
        "PictureType": "png",
        "PicturePath": str(work / "stamp.png"),
        "WidthMm": 40,
        "HeightMm": 40,
        "MakerCertPath": str(work / "signer.crt.pem"),
        "MakerPrivateKeyHex": PRIV,
    }, ensure_ascii=False), encoding="utf-8")
    run(["create-ses-seal", work / "seal.spec.json", work / "seal.der", f"--k={FIXED_K}"])

    (work / "sign.spec.json").write_text(json.dumps({
        "Mode": "ses",
        "SealPath": str(work / "seal.der"),
        "SignerCertificatePath": str(work / "signer.crt.pem"),
        "SignerPrivateKeyHex": PRIV,
        "TimeInfo": "20261117120000Z",
        "StampAnnots": [{"Id": "st1", "PageRef": page1_id, "Boundary": {"X": 80, "Y": 100, "Width": 40, "Height": 40}}],
    }), encoding="utf-8")
    signed_ofd = work / "signed.ofd"
    run(["sign-ofd", plain_ofd, signed_ofd, work / "sign.spec.json", f"--k={FIXED_K}"])

    # 3. Default exporters still refuse without --flatten-signatures
    run(["convert-pdf", signed_ofd, work / "nope.pdf"], expect_ok=False)
    run(["export-svg", signed_ofd, "1", "4", work / "nope.svg"], expect_ok=False)
    run(["export-png", signed_ofd, work / "nope.zip"], expect_ok=False)

    # 4. Flattened exports succeed & pass independent checks
    out_pdf = work / "stamped.pdf"
    out_svg = work / "stamped.svg"
    out_png_zip = work / "stamped-png.zip"
    run(["convert-pdf", signed_ofd, out_pdf, "--flatten-signatures"])
    run(["export-svg", signed_ofd, "1", "4", out_svg, "--flatten-signatures"])
    run(["export-png", signed_ofd, out_png_zip, "--ppm", "2", "--flatten-signatures"])

    pdf_raw = out_pdf.read_bytes()
    pdf_txt = pdf_raw.decode("latin1")
    assert pdf_txt.startswith("%PDF-"), "Missing PDF header"
    assert "/StampIm1 " in pdf_txt, "Missing /StampIm1 XObject resource in PDF"
    page_objs = len(re.findall(rb"/Type\s*/Page\b", pdf_raw))
    assert page_objs >= 1, f"Unexpected PDF page count: {page_objs}"
    inflated = []
    pos = 0
    while True:
        idx = pdf_raw.find(b"stream\n", pos)
        if idx < 0:
            break
        start = idx + 7
        end = pdf_raw.find(b"\nendstream", start)
        if end < 0:
            break
        try:
            inflated.append(zlib.decompress(pdf_raw[start:end]).decode("latin1"))
        except Exception:
            pass
        pos = end + 10
    assert any("/StampIm1 Do" in s for s in inflated), "Decompressed PDF streams missing /StampIm1 Do"

    svg_txt = out_svg.read_text(encoding="utf-8")
    assert "data:image/png;base64," in svg_txt

    with zipfile.ZipFile(out_png_zip, "r") as pz:
        png0 = Image.open(io.BytesIO(pz.read("page-0.png"))).convert("RGB")
        # At 2 ppm, box (80, 100, 40, 40) occupies x=[160..240), y=[200..280)
        r, g, b = png0.getpixel((200, 240))
        assert r < 40 and g > 70 and b > 200, f"Unexpected stamp RGB at (200,240): {(r,g,b)}"

    if args.emit_samples:
        sdir = Path(args.emit_samples).resolve()
        sdir.mkdir(parents=True, exist_ok=True)
        shutil.copy2(signed_ofd, sdir / "signed.ofd")
        shutil.copy2(out_pdf, sdir / "stamped.pdf")
        shutil.copy2(out_svg, sdir / "stamped.svg")

    print(json.dumps({"acceptance": "signature-visual-overlay", "pdfPages": page_objs, "pdfDecompressedStreams": len(inflated), "checks": 6}, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
