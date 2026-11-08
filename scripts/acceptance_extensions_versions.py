#!/usr/bin/env python3
"""Local-only Document Extensions/OFD Version acceptance: independent XML verifies version1.1 and
the two passive custom-namespace extension roots; published static converters refuse without explicit
--omit-document-extensions consent and then reproduce the committed PDF/SVG bytes; extension markup is
absent from the static outputs; committed PNG decodes non-blank. No extension is executed or fetched."""
import argparse
import hashlib
import io
import json
import os
from pathlib import Path
import subprocess
import sys
import xml.etree.ElementTree as ET
import zipfile
from xml.etree.ElementTree import canonicalize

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
samples = root / "samples" / "documents" / "extensions-versions"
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
extensions_json = samples / "extensions.json"
for required in (source, reference_pdf, reference_svg, reference_png, extensions_json):
    if not required.is_file():
        raise AssertionError(f"Missing tracked sample {required}")

try:
    # 1) Independent OFD XML: version and passive extension infoset.
    with zipfile.ZipFile(source) as archive:
        ofd = ET.fromstring(archive.read("OFD.xml"))
        document_root = ofd.find("o:DocBody/o:DocRoot", NS)
        if document_root is None or not (document_root.text or "").strip():
            raise AssertionError("OFD.xml has no default DocRoot")
        document_part = document_root.text.strip()
        document = ET.fromstring(archive.read(document_part))
    version = ofd.get("Version")
    if version != "1.1":
        raise AssertionError(f"Unexpected Version {version}")
    containers = list(document.findall("o:Extensions", NS))
    if len(containers) != 1:
        raise AssertionError(f"Expected one Extensions container, got {len(containers)}")
    container = containers[0]
    roots = list(container)
    if len(roots) != 2:
        raise AssertionError(f"Expected two extension roots, got {len(roots)}")
    namespaces = [child.tag.split("}")[0][1:] for child in roots]
    if namespaces != ["urn:ofdrw:extension:261", "urn:other:261"]:
        raise AssertionError(f"Unexpected extension namespaces {namespaces}")
    if not any("DO-NOT-INTERPRET" in (element.text or "") for element in container.iter()):
        raise AssertionError("Passive extension text not found")
    if not any("中文扩展" in (element.text or "") for element in container.iter()):
        raise AssertionError("Passive Chinese extension text not found")
    attrs = {element.get("Code") for element in container.iter()} | {element.get("Flag") for element in container.iter()}
    if "A1" not in attrs or "true" not in attrs:
        raise AssertionError("Extension attributes not found")
    committed = json.loads(extensions_json.read_text(encoding="utf-8"))
    if committed["Version"] != version:
        raise AssertionError("Committed version differs from OFD.xml")
    committed_infoset = ET.fromstring(committed["Infoset"].strip())

    def infoset_equal(left, right):
        if left.tag != right.tag or dict(left.attrib) != dict(right.attrib):
            return False
        if (left.text or "") != (right.text or ""):
            return False
        children_left = list(left)
        children_right = list(right)
        if len(children_left) != len(children_right):
            return False
        return all(infoset_equal(a, b) for a, b in zip(children_left, children_right))

    if not infoset_equal(container, committed_infoset):
        raise AssertionError("Committed extension infoset differs from the source document")
    report["extensions"] = {"version": version, "roots": len(roots), "namespaces": namespaces,
                            "elements": len(list(container.iter())), "rootCount": committed["Roots"].__len__()}

    # 2) Static outputs must not carry extension markup, and conversion needs explicit consent.
    pdf_bytes = reference_pdf.read_bytes()
    svg_bytes = reference_svg.read_bytes()
    for needle in (b"DO-NOT-INTERPRET", b"urn:ofdrw:extension:261", b"urn:other:261"):
        if needle in pdf_bytes or needle in svg_bytes:
            raise AssertionError(f"Static output unexpectedly contains {needle!r}")
    report["markersAbsent"] = True

    run([executable, "inspect", source])

    no_consent = subprocess.run([str(executable), "convert-pdf", str(source), str(clean / "refused.pdf")], cwd=clean, env=app_env,
                                capture_output=True, text=True, encoding="utf-8")
    if no_consent.returncode == 0:
        raise AssertionError("convert-pdf accepted extensions without explicit omission consent")
    if (clean / "refused.pdf").exists():
        raise AssertionError("Refused PDF conversion left an output file")
    no_consent_svg = subprocess.run([str(executable), "export-svg", str(source), "1", "2", str(clean / "refused.svg")], cwd=clean, env=app_env,
                                    capture_output=True, text=True, encoding="utf-8")
    if no_consent_svg.returncode == 0:
        raise AssertionError("export-svg accepted extensions without explicit omission consent")
    if (clean / "refused.svg").exists():
        raise AssertionError("Refused SVG conversion left an output file")
    report["checks"].append({"command": ["convert-pdf/export-svg refusal without --omit-document-extensions"],
                             "exitCode": no_consent.returncode, "expectedExitCode": "nonzero", "passed": True})

    run([executable, "convert-pdf", source, "source.pdf", "--omit-document-extensions"])
    actual_pdf = (clean / "source.pdf").read_bytes()
    if actual_pdf != pdf_bytes:
        raise AssertionError("Published convert-pdf output differs from the committed reference")
    run([executable, "export-svg", source, "1", "2", "page-1.svg", "--omit-document-extensions"])
    actual_svg = (clean / "page-1.svg").read_bytes()
    if actual_svg != svg_bytes:
        raise AssertionError("Published export-svg output differs from the committed reference")
    run([executable, "export-html", source, "preview.html", "--pages", "1", "--omit-document-extensions"])
    if not (clean / "preview.html").is_file():
        raise AssertionError("export-html produced no output")
    report["reproduced"] = {"pdfSha256": hashlib.sha256(actual_pdf).hexdigest(),
                            "svgSha256": hashlib.sha256(actual_svg).hexdigest()}

    # 3) Committed PNG control: independent Pillow decode and non-blank render.
    from PIL import Image
    image = Image.open(io.BytesIO(reference_png.read_bytes()))
    image.load()
    pixels = list(image.convert("RGB").getdata())
    if all(pixel == pixels[0] for pixel in pixels):
        raise AssertionError("Extensions sample PNG is entirely blank")
    report["png"] = {"dimensions": [image.width, image.height], "distinctColours": len(set(pixels))}

    report["independentTools"] = {"python": sys.version.split()[0], "pillow": getattr(__import__("PIL"), "__version__", "?")}
    report["passed"] = True
except Exception as error:  # noqa: BLE001 - acceptance report
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "extensions-versions-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Extensions/Versions acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'extensions-versions-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)
