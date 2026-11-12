#!/usr/bin/env python3
"""Independent acceptance for the bounded text-only PDF→OFD conversion: inspect the source PDF
contents/MediaBox, inspect converted OFD page XML, compare text/page geometry, verify CLI
re-conversion bytes and export-text, and check an unsupported Type3 PDF refuses."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import zipfile
import xml.etree.ElementTree as ET

parser = argparse.ArgumentParser()
parser.add_argument("--published", required=True)
parser.add_argument("--work-dir", required=True)
parser.add_argument("--dotnet-root", required=True)
args = parser.parse_args()
root = Path(__file__).resolve().parent.parent
published = Path(args.published).resolve()
work = Path(args.work_dir).resolve()
if work.exists():
    parser.error("--work-dir must not already exist")
work.mkdir(parents=True)
clean, empty = work / "clean", work / "empty-path"
clean.mkdir(); empty.mkdir()
samples = root / "samples" / "documents" / "pdf-input"
pdf, ofd, report_path = samples / "convertible.pdf", samples / "converted.ofd", samples / "convert-report.json"
font = root / "tests" / "Ofdrw.Tests" / "Fixtures" / "Composition" / "overlap-wide.ttf"
report = {"platform": sys.platform, "checks": []}
app_env = {"DOTNET_ROOT": str(Path(args.dotnet_root).resolve()), "PATH": str(empty),
           "LANG": "C.UTF-8", "DOTNET_CLI_TELEMETRY_OPTOUT": "1"}
if os.name == "nt":
    app_env["SystemRoot"] = os.environ["SystemRoot"]
executable = published / ("Ofdrw.Cli.exe" if os.name == "nt" else "Ofdrw.Cli")


def run(command, expected=0, cwd=clean):
    result = subprocess.run([str(x) for x in command], cwd=cwd, env=app_env, capture_output=True, text=True, encoding="utf-8")
    report["checks"].append({"command": [str(x) for x in command], "exitCode": result.returncode,
                             "expectedExitCode": expected, "passed": result.returncode == expected})
    if result.returncode != expected:
        raise AssertionError(f"Unexpected exit {result.returncode}: {command}\n{result.stdout}\n{result.stderr}")
    return result


NS = {"o": "http://www.ofdspec.org/2016"}
try:
    pdf_bytes = pdf.read_bytes()
    if not re.search(rb"\(AV\)\s*Tj", pdf_bytes) or b"/MediaBox [0 0 300 200]" not in pdf_bytes:
        raise AssertionError("Source PDF text/MediaBox differs from expectation")
    with zipfile.ZipFile(ofd) as archive:
        if archive.testzip() is not None:
            raise AssertionError("Converted OFD ZIP CRC failure")
        root_xml = ET.fromstring(archive.read("OFD.xml"))
        doc_body = root_xml.find("o:DocBody", NS)
        doc_part = doc_body.find("o:DocRoot", NS).text.strip()
        document = ET.fromstring(archive.read(doc_part))
        pages = document.find("o:Pages", NS)
        if pages is None or len(pages) != 1:
            raise AssertionError("Converted OFD page count is not 1")
        doc_dir = os.path.dirname(doc_part)
        page = ET.fromstring(archive.read(f"{doc_dir}/" + pages[0].get("BaseLoc")))
    area = page.find("o:Area", NS)
    box = area.find("o:PhysicalBox", NS)
    x, y, w, h = (float(v) for v in box.text.split())
    expected_w, expected_h = 300 * 25.4 / 72, 200 * 25.4 / 72
    if abs(w - expected_w) > 1e-3 or abs(h - expected_h) > 1e-3:
        raise AssertionError("Converted OFD page geometry differs from PDF MediaBox mm")
    texts = [code.text or "" for code in page.iter("{http://www.ofdspec.org/2016}TextCode")]
    if "".join(texts) != "AV":
        raise AssertionError(f"Converted OFD text differs: {texts}")
    committed = json.loads(report_path.read_text(encoding="utf-8"))
    if committed["PageCount"] != 1 or committed["Pages"][0]["Runs"] != 1:
        raise AssertionError("Committed conversion report differs")

    generated = clean / "generated.ofd"
    run([executable, "pdf-to-ofd", pdf, generated, "--font", font])
    if generated.read_bytes() != ofd.read_bytes():
        raise AssertionError("CLI re-conversion bytes differ from committed OFD")
    exported = run([executable, "export-text", ofd, clean / "text.txt"])
    if "AV" not in (clean / "text.txt").read_text(encoding="utf-8"):
        raise AssertionError("Converted OFD export-text does not contain AV")
    unsupported = subprocess.run([str(executable), "pdf-to-ofd", str(samples / "type3-unsupported.pdf"),
                                  str(clean / "bad.ofd"), "--font", str(font)], cwd=clean, env=app_env,
                                 capture_output=True, text=True, encoding="utf-8")
    if unsupported.returncode == 0:
        raise AssertionError("Type3 PDF was converted")
    report["checks"].append({"check": "Type3 conversion refusal", "passed": True})
    report["independent"] = {"text": "AV", "widthMm": w, "heightMm": h, "runs": 1}
    report["passed"] = True
except Exception as error:  # noqa: BLE001
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "pdf-ofd-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"PDF→OFD acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'pdf-ofd-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)
