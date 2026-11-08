#!/usr/bin/env python3
"""Local-only merged-header (Header RowSpan) acceptance: independent OFD XML shows the repeated
merged header text on every table page, published converters reproduce committed PDF/SVG bytes,
plain inspect works, and the committed PNG decodes non-blank. No network/deployment/signing."""
import argparse
import hashlib
import io
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
import zipfile

parser = argparse.ArgumentParser()
parser.add_argument("--dotnet", default=os.environ.get("DOTNET_ROOT"))
parser.add_argument("--published", required=True)
parser.add_argument("--assets", help="Optional fixture directory for context")
parser.add_argument("--work-dir", required=True, help="Must not already exist")
parser.add_argument("--dotnet-root", required=True)
args = parser.parse_args()
root = Path(__file__).resolve().parent.parent
published = Path(args.published).resolve()
work = Path(args.work_dir).resolve()
if work.exists():
    parser.error("--work-dir must not already exist")
work.mkdir(parents=True)
clean = work / "clean"
clean.mkdir()
empty = work / "empty-path"
empty.mkdir()
samples = root / "samples" / "documents" / "header-rowspan"
report = {"platform": sys.platform, "workDirectory": str(work), "checks": [], "passed": False}
NS = {"o": "http://www.ofdspec.org/2016"}


def run(command, expected=0, cwd=clean, env=None):
    result = subprocess.run([str(x) for x in command], cwd=cwd, env=env, capture_output=True, text=True, encoding="utf-8")
    report["checks"].append({"command": [str(x) for x in command], "exitCode": result.returncode,
                             "expectedExitCode": expected, "passed": result.returncode == expected})
    if result.returncode != expected:
        raise AssertionError(f"Unexpected exit {result.returncode}: {command}\n{result.stdout}\n{result.stderr}")
    return result


app_env = {"DOTNET_ROOT": str(Path(args.dotnet_root).resolve()), "PATH": str(empty),
           "LANG": "C.UTF-8", "DOTNET_CLI_TELEMETRY_OPTOUT": "1"}
if os.name == "nt":
    app_env["SystemRoot"] = os.environ["SystemRoot"]
executable = published / ("Ofdrw.Cli.exe" if os.name == "nt" else "Ofdrw.Cli")
source = samples / "source.ofd"
reference_pdf = samples / "source.pdf"
reference_svg = samples / "page-1.svg"
reference_png = samples / "page-1.png"
flow_json = samples / "flow.json"
for required in (source, reference_pdf, reference_svg, reference_png, flow_json):
    if not required.is_file():
        raise AssertionError(f"Missing tracked sample {required}")

try:
    # 1) Independent OFD XML: every page content part repeats the merged-header cell text.
    header_text = "中文表单"
    with zipfile.ZipFile(source) as archive:
        names = [name for name in archive.namelist() if name.endswith(".xml")]
        pages = []
        for name in names:
            try:
                document = ET.fromstring(archive.read(name))
            except ET.ParseError:
                continue
            if document.tag == "{http://www.ofdspec.org/2016}Page":
                texts = [code.text or "" for code in document.iter("{http://www.ofdspec.org/2016}TextCode")]
                pages.append((name, texts))
        if len(pages) < 2:
            raise AssertionError(f"Expected at least 2 page parts, found {len(pages)}")
        repeated = [name for name, texts in pages if any(header_text in text for text in texts)]
        if len(repeated) != len(pages):
            raise AssertionError(f"Merged header text missing on some pages: {len(repeated)}/{len(pages)}")
    trace = json.loads(flow_json.read_text(encoding="utf-8"))
    header_lines = [line for line in trace["Lines"] if line.get("Header")]
    if not header_lines:
        raise AssertionError("flow.json has no header lines")
    body_rows = sorted({line["Row"] for line in trace["Lines"] if not line.get("Header")})
    if not body_rows or body_rows[0] < 2:
        raise AssertionError(f"Body rows must start after the 2-row header band, got {body_rows[:3]}")
    report["structure"] = {"pages": len(pages), "repeatedHeaderPages": len(repeated),
                           "headerLines": len(header_lines), "bodyRows": body_rows[:3]}

    # 2) Published operations tolerate and reproduce committed deterministic outputs.
    run([executable, "inspect", source])
    run([executable, "convert-pdf", source, "source.pdf"])
    actual_pdf = (clean / "source.pdf").read_bytes()
    if actual_pdf != reference_pdf.read_bytes():
        raise AssertionError("Published convert-pdf output differs from the committed reference")
    run([executable, "export-svg", source, "1", "2", "page-1.svg"])
    actual_svg = (clean / "page-1.svg").read_bytes()
    if actual_svg != reference_svg.read_bytes():
        raise AssertionError("Published export-svg output differs from the committed reference")
    pdf_pages = actual_pdf.decode("latin-1").count("/Type /Page ")
    if pdf_pages < len(pages):
        raise AssertionError(f"PDF page count {pdf_pages} below table page count {len(pages)}")
    report["reproduced"] = {"pdfSha256": hashlib.sha256(actual_pdf).hexdigest(),
                            "svgSha256": hashlib.sha256(actual_svg).hexdigest(), "pdfPages": pdf_pages}

    # 3) Committed PNG control: independent Pillow decode and non-blank render.
    from PIL import Image
    image = Image.open(io.BytesIO(reference_png.read_bytes()))
    image.load()
    pixels = list(image.convert("RGB").getdata())
    if all(pixel == pixels[0] for pixel in pixels):
        raise AssertionError("Header RowSpan sample PNG is entirely blank")
    report["png"] = {"dimensions": [image.width, image.height], "distinctColours": len(set(pixels))}

    report["independentTools"] = {"python": sys.version.split()[0], "pillow": getattr(__import__("PIL"), "__version__", "?")}
    report["passed"] = True
except Exception as error:  # noqa: BLE001 - acceptance report
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "header-rowspan-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Header RowSpan acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'header-rowspan-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)
