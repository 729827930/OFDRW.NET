#!/usr/bin/env python3
"""Local-only multi-source cluster region acceptance: independent OFD XML confirms the unequal-count
cluster and its source origin; the committed conservative hit record matches the recomputed origin;
published convert-pdf reproduces the committed PDF; committed PNG decodes non-blank. The port never
uses output glyph spacing as source coordinates and never executes text. No network/deployment."""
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
samples = root / "samples" / "documents" / "cluster-regions"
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
reference_png = samples / "page-1.png"
regions_json = samples / "regions.json"
for required in (source, reference_pdf, reference_png, regions_json):
    if not required.is_file():
        raise AssertionError(f"Missing tracked sample {required}")

try:
    # 1) Independent OFD XML: one whole unequal-count multi-source cluster with explicit X/Y.
    cluster = None
    with zipfile.ZipFile(source) as archive:
        for name in archive.namelist():
            if not name.endswith(".xml"):
                continue
            try:
                document = ET.fromstring(archive.read(name))
            except ET.ParseError:
                continue
            for text_object in document.iter("{http://www.ofdspec.org/2016}TextObject"):
                transform = text_object.find("o:CGTransform", NS)
                code = text_object.find("o:TextCode", NS)
                if transform is None or code is None:
                    continue
                code_count = int(transform.get("CodeCount"))
                glyph_count = int(transform.get("GlyphCount"))
                if glyph_count > 1 and glyph_count != code_count:
                    box = [float(v) for v in text_object.get("Boundary").split()]
                    x = float(code.get("X", "0"))
                    y = float(code.get("Y", "0"))
                    if text_object.get("CTM") not in (None, "1 0 0 1 0 0"):
                        raise AssertionError("Sample fixture expects identity CTM")
                    cluster = {"text": code.text or "", "codeCount": code_count, "glyphCount": glyph_count,
                               "origin": [box[0] + x, box[1] + y]}
    if cluster is None:
        raise AssertionError("No unequal-count multi-source cluster found")
    expected_text = "\U00020000V"
    if cluster["text"] != expected_text:
        raise AssertionError(f"Unexpected cluster text {cluster['text']!r}")
    if len(cluster["text"].encode("utf-16-le")) // 2 != cluster["codeCount"]:
        raise AssertionError("CodeCount does not match UTF16 source length")
    trace = json.loads(regions_json.read_text(encoding="utf-8"))
    committed_origin = [trace["Origin"]["X"], trace["Origin"]["Y"]]
    if committed_origin != cluster["origin"]:
        raise AssertionError(f"Committed origin {committed_origin} != XML origin {cluster['origin']}")
    hits = trace["Hits"]
    if len(hits) != 1:
        raise AssertionError(f"Expected one whole-cluster hit, got {len(hits)}")
    hit = hits[0]
    if hit["Text"] != expected_text or hit["Utf16Length"] != cluster["codeCount"]:
        raise AssertionError("Hit text/UTF16 length mismatch")
    if hit["GlyphCount"] != cluster["glyphCount"] or hit["SourceScalarCount"] != 2:
        raise AssertionError("Hit source/glyph counts mismatch")
    if [hit["Baseline"]["X"], hit["Baseline"]["Y"]] != cluster["origin"]:
        raise AssertionError("Hit baseline must be the source origin, not a glyph position")
    if "Characters" in hit:
        raise AssertionError("Conservative cluster hit must not expose per-character coordinates")
    report["cluster"] = {"text": expected_text, "codeCount": cluster["codeCount"],
                         "glyphCount": cluster["glyphCount"], "origin": cluster["origin"], "hits": len(hits)}

    # 2) Published operations reproduce committed deterministic outputs.
    run([executable, "inspect", source])
    run([executable, "convert-pdf", source, "source.pdf"])
    actual_pdf = (clean / "source.pdf").read_bytes()
    if actual_pdf != reference_pdf.read_bytes():
        raise AssertionError("Published convert-pdf output differs from the committed reference")
    report["reproduced"] = {"pdfSha256": hashlib.sha256(actual_pdf).hexdigest(),
                            "pdfPages": actual_pdf.decode("latin-1").count("/Type /Page ")}

    # 3) Committed PNG control: independent Pillow decode and non-blank render.
    from PIL import Image
    image = Image.open(io.BytesIO(reference_png.read_bytes()))
    image.load()
    pixels = list(image.convert("RGB").getdata())
    if all(pixel == pixels[0] for pixel in pixels):
        raise AssertionError("Cluster region sample PNG is entirely blank")
    report["png"] = {"dimensions": [image.width, image.height], "distinctColours": len(set(pixels))}

    report["independentTools"] = {"python": sys.version.split()[0], "pillow": getattr(__import__("PIL"), "__version__", "?")}
    report["passed"] = True
except Exception as error:  # noqa: BLE001 - acceptance report
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "cluster-region-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Cluster region acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'cluster-region-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)
