#!/usr/bin/env python3
"""Local-only Stamp annotation acceptance: published CLI output plus independent ZIP/XML/PDF/PNG checks.
No deployment, network, font download, signing or credential access. The source sample is a
test-generated OFD whose Stamp annotations carry only static appearances; no signature validity
is claimed or checked."""
import argparse
import hashlib
import io
import json
import os
from pathlib import Path
import re
import struct
import subprocess
import sys
import xml.etree.ElementTree as ET
import zipfile
import zlib

parser = argparse.ArgumentParser()
parser.add_argument("--dotnet", default=os.environ.get("DOTNET_ROOT"))
parser.add_argument("--published", required=True, help="Existing Ofdrw.Cli publish directory")
parser.add_argument("--assets", help="Optional fixture directory printed for context")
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
samples = root / "samples" / "documents" / "stamp-annotations"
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
reference_pdf = samples / "flat.pdf"
reference_svg = samples / "page-1.svg"
reference_png = samples / "page-1.png"
for required in (source, reference_pdf, reference_svg, reference_png):
    if not required.is_file():
        raise AssertionError(f"Missing tracked sample {required}")

try:
    # 1) Independent OFD structure: Type=Stamp, bounded Subtype/Parameters, PageAnnot association.
    with zipfile.ZipFile(source) as archive:
        names = archive.namelist()
        index_name = None
        for name in names:
            if name.endswith("OfdrwNet-Annotations.xml") or name.endswith("Annotations.xml"):
                index_name = name
        if index_name is None:
            raise AssertionError("No annotation index part")
        index_xml = archive.read(index_name)
        page_parts = []
        for match in re.finditer(rb'<ofd:FileLoc>([^<]+)</ofd:FileLoc>', index_xml):
            page_parts.append(match.group(1).decode("utf-8").lstrip("/"))
        if not page_parts:
            raise AssertionError("No PageAnnot parts referenced")
        stamps = []
        for part in page_parts:
            if part not in names:
                raise AssertionError(f"Missing PageAnnot part {part}")
            document = ET.fromstring(archive.read(part))
            for annot in document.findall("o:Annot", NS):
                if annot.get("Type", "").lower() == "stamp":
                    stamps.append(annot)
        if len(stamps) < 3:
            raise AssertionError(f"Expected at least 3 Stamp annotations, found {len(stamps)}")
        subtypes = sorted(annot.get("Subtype", "") for annot in stamps)
        if subtypes != ["image-stamp", "path-stamp", "text-stamp"]:
            raise AssertionError(f"Unexpected Stamp subtypes {subtypes}")
        parameters = stamps[0].find("o:Parameters", NS)
        if parameters is None or len(parameters.findall("o:Parameter", NS)) < 2:
            raise AssertionError("Stamp Parameters were not preserved")
        block_counts = 0
        for annot in stamps:
            appearance = annot.find("o:Appearance", NS)
            if appearance is None:
                raise AssertionError("Stamp without Appearance")
            block_counts += len(appearance.findall(".//o:PageBlock", NS))
        if block_counts < 3:
            raise AssertionError(f"Expected transparent PageBlocks, found {block_counts}")
    report["annotations"] = {"indexPart": index_name, "pageParts": page_parts,
                             "stamps": len(stamps), "subtypes": subtypes, "pageBlocks": block_counts}

    # 2) Published CLI must reproduce the committed deterministic PDF and SVG bytes.
    run([executable, "convert-pdf", source, "flat.pdf", "--flatten-annotations"])
    actual_pdf = (clean / "flat.pdf").read_bytes()
    if actual_pdf != reference_pdf.read_bytes():
        raise AssertionError("Published convert-pdf output differs from the committed reference")
    run([executable, "export-svg", source, "1", "2", "page-1.svg", "--flatten-annotations"])
    actual_svg = (clean / "page-1.svg").read_bytes()
    if actual_svg != reference_svg.read_bytes():
        raise AssertionError("Published export-svg output differs from the committed reference")
    report["reproduced"] = {"flatPdfSha256": hashlib.sha256(actual_pdf).hexdigest(),
                            "page1SvgSha256": hashlib.sha256(actual_svg).hexdigest()}

    # 3) Interactive flatten consent must remain explicit on both converters.
    run([executable, "convert-pdf", source, "unsupported.pdf"], expected=1)
    if (clean / "unsupported.pdf").exists():
        raise AssertionError("Refused PDF left an output file")
    run([executable, "export-svg", source, "1", "2", "unsupported.svg"], expected=1)
    if (clean / "unsupported.svg").exists():
        raise AssertionError("Refused SVG left an output file")

    # 4) Independent PDF structure: two pages, Flate content with text operators.
    text = actual_pdf.decode("latin-1")
    if text.count("/Type /Page ") < 2:
        raise AssertionError("Expected two PDF pages")
    streams = 0
    for match in re.finditer(r"stream\n", text):
        start = match.end()
        end = text.find("\nendstream", start)
        if end < 0:
            continue
        body = actual_pdf[start:end]
        dict_start = text.rfind("<<", 0, match.start())
        dictionary = text[dict_start:match.start()]
        if "/FlateDecode" in dictionary:
            try:
                body = zlib.decompress(body)
            except zlib.error:
                continue
        if body.startswith(b"%PDF") or b"stream" in body[:8]:
            continue
        if b"BT" in body or b" cm" in body or b" f" in body:
            streams += 1
    if streams < 2:
        raise AssertionError(f"Expected at least 2 PDF content streams, found {streams}")
    report["pdf"] = {"pages": text.count("/Type /Page "), "contentStreams": streams}

    # 5) PNG control: independent Pillow decode and non-empty stamp ink.
    from PIL import Image
    image = Image.open(io.BytesIO(reference_png.read_bytes()))
    image.load()
    pixels = list(image.convert("RGB").getdata())
    background = pixels[0]
    if all(pixel == background for pixel in pixels):
        raise AssertionError("Stamp control PNG is entirely blank")
    report["png"] = {"dimensions": [image.width, image.height], "distinctColours": len(set(pixels))}

    # 6) SVG must parse as XML and contain visible path/group content.
    svg = ET.fromstring(actual_svg)
    if svg.tag != "{http://www.w3.org/2000/svg}svg":
        raise AssertionError("Unexpected SVG root")
    if len(svg.findall(".//{http://www.w3.org/2000/svg}path")) < 2:
        raise AssertionError("Stamp SVG has no path content")
    report["svg"] = {"paths": len(svg.findall(".//{http://www.w3.org/2000/svg}path"))}

    report["independentTools"] = {"python": sys.version.split()[0], "pillow": getattr(__import__("PIL"), "__version__", "?")}
    report["passed"] = True
except Exception as error:  # noqa: BLE001 - acceptance report
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "stamp-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Stamp acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'stamp-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)
