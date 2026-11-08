#!/usr/bin/env python3
"""Local-only CLICK URI object-link acceptance: independent OFD ZIP/XML structure, published
convert-pdf/export-svg byte reproduction, explicit flatten/omission consent, PDF /URI tokens and
malicious-scheme refusal. No network, deployment, signing, credentials or link execution."""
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
samples = root / "samples" / "documents" / "uri-actions"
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
reference_svg = samples / "omitted.svg"
reference_png = samples / "page-1.png"
region_doc = samples / "region.ofd"
for required in (source, reference_pdf, reference_svg, reference_png, region_doc):
    if not required.is_file():
        raise AssertionError(f"Missing tracked sample {required}")


def page_actions(data):
    "Return [(part, annot_owner_tag, action)] for Actions under direct Path/Text/Image hosts."
    found = []
    with zipfile.ZipFile(io.BytesIO(data)) as archive:
        for name in archive.namelist():
            if not name.endswith(".xml"):
                continue
            try:
                document = ET.fromstring(archive.read(name))
            except ET.ParseError:
                continue
            for actions in document.iter("{http://www.ofdspec.org/2016}Actions"):
                owner = [element for element in document.iter() if actions in list(element)]
                found.append((name, actions))
    return found


def uri_actions(data):
    result = []
    with zipfile.ZipFile(io.BytesIO(data)) as archive:
        for name in archive.namelist():
            if not name.endswith(".xml"):
                continue
            try:
                document = ET.fromstring(archive.read(name))
            except ET.ParseError:
                continue
            for action in document.iter("{http://www.ofdspec.org/2016}Action"):
                for uri in action.findall("o:URI", NS):
                    result.append((name, uri.get("URI", ""), uri.get("Base")))
    return result


try:
    # 1) Independent OFD structure: three bounded URI hosts plus one explicit Region sample.
    actions = page_actions(source.read_bytes())
    uris = uri_actions(source.read_bytes())
    if len(uris) != 3:
        raise AssertionError(f"Expected 3 URI actions, found {len(uris)}")
    values = sorted(value for _, value, _ in uris)
    if values != ["https://example.com/docs/a", "https://example.com/docs/b", "mailto:owner@example.com"]:
        raise AssertionError(f"Unexpected URIs {values}")
    if not any(base == "https://example.com/docs/" for _, _, base in uris):
        raise AssertionError("URI Base was not preserved")
    region_uris = uri_actions(region_doc.read_bytes())
    if len(region_uris) != 1:
        raise AssertionError("Region sample URI missing")
    with zipfile.ZipFile(io.BytesIO(region_doc.read_bytes())) as region_archive:
        region_parts = [name for name in region_archive.namelist() if name.endswith(".xml")]
        region_regions = 0
        for name in region_parts:
            document = ET.fromstring(region_archive.read(name))
            region_regions += len(list(document.iter("{http://www.ofdspec.org/2016}Region")))
    if region_regions < 1:
        raise AssertionError("Explicit link Region was not preserved")
    report["structure"] = {"uriActions": len(uris), "uris": values, "regionLinks": region_regions}

    # 2) Published converters reproduce committed deterministic PDF/SVG bytes.
    run([executable, "convert-pdf", source, "flat.pdf"])
    actual_pdf = (clean / "flat.pdf").read_bytes()
    if actual_pdf != reference_pdf.read_bytes():
        raise AssertionError("Published convert-pdf output differs from the committed reference")
    run([executable, "export-svg", source, "1", "2", "omitted.svg", "--omit-object-links"])
    actual_svg = (clean / "omitted.svg").read_bytes()
    if actual_svg != reference_svg.read_bytes():
        raise AssertionError("Published export-svg output differs from the committed reference")
    report["reproduced"] = {"flatPdfSha256": hashlib.sha256(actual_pdf).hexdigest(),
                            "omittedSvgSha256": hashlib.sha256(actual_svg).hexdigest()}

    # 3) Explicit omission consent: interactive SVG export without the flag must refuse.
    run([executable, "export-svg", source, "1", "2", "unsupported.svg"], expected=1)
    if (clean / "unsupported.svg").exists():
        raise AssertionError("Refused SVG left an output file")

    # 4) Independent PDF token checks: URI annotations present, no Dest, readable ASCII URIs.
    pdf_text = actual_pdf.decode("latin-1")
    if pdf_text.count("/S /URI") != 3:
        raise AssertionError("Expected three PDF URI actions")
    if "/Dest" in pdf_text:
        raise AssertionError("External-only document unexpectedly emitted a Dest link")
    for value in values:
        if f"/URI ({value})" not in pdf_text:
            raise AssertionError(f"PDF URI token missing for {value}")
    report["pdf"] = {"uriActions": pdf_text.count("/S /URI"), "destActions": pdf_text.count("/Dest")}

    # 5) A malicious scheme must be refused by the published CLI without output.
    with zipfile.ZipFile(io.BytesIO(source.read_bytes())) as archive:
        bad_entries = []
        for name in archive.namelist():
            data = archive.read(name)
            if name.endswith(".xml"):
                text = data.decode("utf-8")
                if "https://example.com/docs/a" in text:
                    data = text.replace("https://example.com/docs/a", "javascript:alert(1)", 1).encode("utf-8")
            bad_entries.append((name, data))
    with zipfile.ZipFile(clean / "hostile.ofd", "w", zipfile.ZIP_DEFLATED) as output:
        for name, data in bad_entries:
            output.writestr(name, data)
    run([executable, "convert-pdf", "hostile.ofd", "hostile.pdf"], expected=1)
    if (clean / "hostile.pdf").exists():
        raise AssertionError("Refused hostile document left an output file")
    report["refusal"] = {"scheme": "javascript", "exit": 1, "outputAbsent": True}

    # 6) Committed PNG control: independent Pillow decode and non-blank render.
    from PIL import Image
    image = Image.open(io.BytesIO(reference_png.read_bytes()))
    image.load()
    pixels = list(image.convert("RGB").getdata())
    if all(pixel == pixels[0] for pixel in pixels):
        raise AssertionError("URI sample PNG is entirely blank")
    report["png"] = {"dimensions": [image.width, image.height], "distinctColours": len(set(pixels))}

    # 7) Omitted SVG must parse and contain no interactive anchor element.
    svg = ET.fromstring(actual_svg)
    if svg.tag != "{http://www.w3.org/2000/svg}svg":
        raise AssertionError("Unexpected SVG root")
    if svg.findall(".//{http://www.w3.org/2000/svg}a"):
        raise AssertionError("Omitted SVG unexpectedly contains anchors")
    report["svg"] = {"paths": len(svg.findall(".//{http://www.w3.org/2000/svg}path"))}

    report["independentTools"] = {"python": sys.version.split()[0], "pillow": getattr(__import__("PIL"), "__version__", "?")}
    report["passed"] = True
except Exception as error:  # noqa: BLE001 - acceptance report
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "uri-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"URI acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'uri-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)
