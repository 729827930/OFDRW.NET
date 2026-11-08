#!/usr/bin/env python3
"""Independent acceptance for the bounded read-only PDF probe: parse xref/trailer/page tree
and zlib-decode page content streams without third-party PDF libraries, compare against the
committed report and published `inspect-pdf`, and verify explicit refusal paths."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import zlib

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
sample, report_path = samples / "sample.pdf", samples / "report.json"
report = {"platform": sys.platform, "checks": []}


def run(command, expected=0, cwd=clean):
    result = subprocess.run([str(x) for x in command], cwd=cwd, env=app_env, capture_output=True, text=True, encoding="utf-8")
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
try:
    data = sample.read_bytes()
    if not data.startswith(b"%PDF-1."):
        raise AssertionError("Sample is not a classic PDF")
    startxref = data.rfind(b"startxref")
    if startxref < 0:
        raise AssertionError("startxref missing")
    xref_offset = int(re.search(rb"startxref\s+(\d+)", data[startxref:]).group(1))
    if not data[xref_offset:xref_offset + 4] == b"xref":
        raise AssertionError("Expected classic xref table")
    trailer_at = data.find(b"trailer", xref_offset)
    trailer = data[trailer_at:data.find(b"startxref", trailer_at)]
    root_ref = re.search(rb"/Root\s+(\d+)\s+(\d+)\s+R", trailer)
    if not root_ref:
        raise AssertionError("trailer Root missing")
    if b"/Encrypt" in trailer:
        raise AssertionError("sample unexpectedly encrypted")
    entries = {}
    section = data[xref_offset:trailer_at]
    lines = [line.strip() for line in section.splitlines() if line.strip()]
    if not lines or lines[0] != b"xref":
        raise AssertionError("xref keyword missing")
    index = 1
    while index < len(lines):
        first, count = (int(x) for x in lines[index].split())
        index += 1
        for item in range(count):
            offset, gen, status = lines[index].split()
            index += 1
            if status == b"n":
                entries[first + item] = int(offset)
    if not entries:
        raise AssertionError("No in-use xref entries")

    def object_body(number):
        at = entries[number]
        header = re.match(rb"\s*" + str(number).encode() + rb"\s+\d+\s+obj", data[at:])
        if not header:
            raise AssertionError(f"object {number} header mismatch")
        start = at + header.end()
        end = data.find(b"endobj", start)
        if end < 0:
            raise AssertionError(f"object {number} endobj missing")
        return data[start:end]

    root = object_body(int(root_ref.group(1)))
    pages_ref = re.search(rb"/Pages\s+(\d+)\s+\d+\s+R", root)
    if not pages_ref:
        raise AssertionError("catalog Pages missing")
    page_refs = []

    def walk(number):
        body = object_body(number)
        kids = re.search(rb"/Kids\s*\[(.*?)\]", body, re.S)
        if kids:
            for ref in re.finditer(rb"(\d+)\s+\d+\s+R", kids.group(1)):
                walk(int(ref.group(1)))
            return
        page_refs.append(number)

    walk(int(pages_ref.group(1)))
    report["independent"] = {"pages": len(page_refs), "objects": len(entries)}
    sizes = []
    content_total = 0
    for number in page_refs:
        body = object_body(number)
        media = re.search(rb"/MediaBox\s*\[([^\]]+)\]", body)
        if not media:
            raise AssertionError("leaf MediaBox missing")
        values = [float(x) for x in media.group(1).split()]
        sizes.append((abs(values[2] - values[0]), abs(values[3] - values[1])))
        contents = re.search(rb"/Contents\s+(\d+)\s+\d+\s+R", body)
        if not contents:
            raise AssertionError("Contents reference missing")
        stream = object_body(int(contents.group(1)))
        stream_at = stream.find(b"stream")
        if stream_at < 0:
            raise AssertionError("Content stream marker missing")
        length = int(re.search(rb"/Length\s+(\d+)", stream[:stream_at]).group(1))
        begin = stream_at + len(b"stream")
        while begin < len(stream) and stream[begin] in b"\r\n":
            begin += 1
        compressed = stream[begin:begin + length]
        decoded = zlib.decompress(compressed)
        content_total += len(decoded)
        report["checks"].append({"check": "zlib content stream", "page": len(sizes), "compressed": len(compressed),
                                 "decoded": len(decoded), "passed": True})

    committed = json.loads(report_path.read_text(encoding="utf-8"))
    if committed["PageCount"] != len(page_refs) or committed["TextExtractionSupported"] is not False or committed["Encrypted"] is not False:
        raise AssertionError("Committed report page/extraction flags differ")
    for index, (page, size) in enumerate(zip(committed["Pages"], sizes)):
        if abs(page["Width"] - size[0]) > 1e-6 or abs(page["Height"] - size[1]) > 1e-6:
            raise AssertionError(f"Committed page {index+1} size differs from independent MediaBox")
        if page["ContentBytes"] <= 0 or page["FlateDecoded"] is not True or page["Filters"] != ["FlateDecode"]:
            raise AssertionError(f"Committed page {index+1} stream flags differ")
    if sum(page["ContentBytes"] for page in committed["Pages"]) != content_total:
        raise AssertionError("Committed page content byte total differs from zlib-decoded total")

    inspected = run([executable, "inspect-pdf", sample])
    live = json.loads(inspected.stdout)
    for field in ("HeaderVersion", "PageCount", "Encrypted", "TextExtractionSupported"):
        if live[field] != committed[field]:
            raise AssertionError(f"CLI {field} differs from committed report")
    if [p["ContentBytes"] for p in live["Pages"]] != [p["ContentBytes"] for p in committed["Pages"]]:
        raise AssertionError("CLI page content bytes differ")

    encrypted = bytearray(data)
    insert_at = trailer_at + len(b"trailer")
    encrypted[insert_at:insert_at] = b" << /Encrypt 99 0 R >>"
    (clean / "encrypted.pdf").write_bytes(encrypted)
    result = subprocess.run([str(executable), "inspect-pdf", str(clean / "encrypted.pdf")], cwd=clean, env=app_env,
                            capture_output=True, text=True, encoding="utf-8")
    if result.returncode == 0:
        raise AssertionError("Encrypted PDF was accepted")
    truncated = clean / "truncated.pdf"
    truncated.write_bytes(data[: len(data) // 2])
    result = subprocess.run([str(executable), "inspect-pdf", str(truncated)], cwd=clean, env=app_env,
                            capture_output=True, text=True, encoding="utf-8")
    if result.returncode == 0:
        raise AssertionError("Truncated PDF was accepted")
    report["checks"].append({"check": "encrypted/truncated refusal", "passed": True})
    report["independentTools"] = {"python": sys.version.split()[0], "zlib": zlib.ZLIB_VERSION}
    report["passed"] = True
except Exception as error:  # noqa: BLE001
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "pdf-input-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"PDF input acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'pdf-input-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)
