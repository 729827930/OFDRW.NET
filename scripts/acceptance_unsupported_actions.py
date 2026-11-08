#!/usr/bin/env python3
"""Local-only unsupported object-action acceptance: page loading/rendering/PDF/SVG tolerate
well-formed GotoA/Sound/Movie/PO/DO/automatic actions as read-only metadata, CLI inspect-links
reports them, converters reproduce committed bytes, and merge/editing refuses them explicitly.
No execution, network, deployment, signing or credential access."""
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
samples = root / "samples" / "documents" / "unsupported-actions"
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
    # 1) Independent XML: unsupported action kinds are present in the source document.
    kinds = []
    with zipfile.ZipFile(source) as archive:
        for name in archive.namelist():
            if not name.endswith(".xml"):
                continue
            try:
                document = ET.fromstring(archive.read(name))
            except ET.ParseError:
                continue
            for action in document.iter("{http://www.ofdspec.org/2016}Action"):
                event = action.get("Event", "")
                children = [child.tag.split("}")[-1] for child in action if child.tag.split("}")[-1] != "Region"]
                if event != "CLICK":
                    kinds.append(f"Event:{event}")
                else:
                    kinds.extend(children)
    required_kinds = {"GotoA", "Sound", "Movie", "PO", "DO", "CustomAction", "Event:PO"}
    if not required_kinds.issubset(set(kinds)):
        raise AssertionError(f"Missing unsupported action kinds: {sorted(required_kinds - set(kinds))}")
    report["structure"] = {"actions": len(kinds), "kinds": sorted(set(kinds))}

    # 2) Publication tolerates them for read-only operations and reports them.
    run([executable, "inspect", source])
    inspected = run([executable, "inspect-links", source])
    inspected_json = json.loads(inspected.stdout)
    unsupported = sum(len(page.get("UnsupportedActions") or []) for page in inspected_json)
    if unsupported < 6:
        raise AssertionError(f"inspect-links reported too few unsupported actions: {unsupported}")
    report["inspection"] = {"unsupportedActionsReported": unsupported}

    # 3) Deterministic converter output: only supported URI links reach PDF; static SVG stays static.
    run([executable, "convert-pdf", source, "flat.pdf"])
    actual_pdf = (clean / "flat.pdf").read_bytes()
    if actual_pdf != reference_pdf.read_bytes():
        raise AssertionError("Published convert-pdf output differs from the committed reference")
    text = actual_pdf.decode("latin-1")
    if text.count("/S /URI") != 1:
        raise AssertionError("Expected exactly one supported URI link in PDF output")
    if "/Dest" in text:
        raise AssertionError("Unexpected Dest link in PDF output")
    run([executable, "export-svg", source, "1", "2", "page-1.svg"])
    actual_svg = (clean / "page-1.svg").read_bytes()
    if actual_svg != reference_svg.read_bytes():
        raise AssertionError("Published export-svg output differs from the committed reference")
    if b"<a " in actual_svg:
        raise AssertionError("Static SVG unexpectedly contains an interactive anchor")
    report["reproduced"] = {"flatPdfSha256": hashlib.sha256(actual_pdf).hexdigest(),
                            "page1SvgSha256": hashlib.sha256(actual_svg).hexdigest(),
                            "pdfUriLinks": text.count("/S /URI"), "pdfDestLinks": text.count("/Dest")}

    # 4) Merge must refuse explicitly and leave no output file.
    run([executable, "merge-ofd", "merged.ofd", source], expected=1)
    if (clean / "merged.ofd").exists():
        raise AssertionError("Refused merge left an output file")
    report["mergeRefusal"] = {"exit": 1, "outputAbsent": True}

    # 5) Committed PNG control: independent Pillow decode and non-blank render.
    from PIL import Image
    image = Image.open(io.BytesIO(reference_png.read_bytes()))
    image.load()
    pixels = list(image.convert("RGB").getdata())
    if all(pixel == pixels[0] for pixel in pixels):
        raise AssertionError("Unsupported-action sample PNG is entirely blank")
    report["png"] = {"dimensions": [image.width, image.height], "distinctColours": len(set(pixels))}

    report["independentTools"] = {"python": sys.version.split()[0], "pillow": getattr(__import__("PIL"), "__version__", "?")}
    report["passed"] = True
except Exception as error:  # noqa: BLE001 - acceptance report
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "unsupported-action-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Unsupported-action acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'unsupported-action-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)
