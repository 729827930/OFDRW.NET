#!/usr/bin/env python3
"""Independent acceptance for bounded PDF text extraction: literal ToUnicode/ASCII text in
synthetic handcrafted PDFs is checked against the committed report and published CLI; an
unsupported Type3 sample must refuse. No third-party PDF library is used."""
import argparse
import json
import os
from pathlib import Path
import re
import subprocess
import sys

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
simple, type0, unsupported = samples / "simple.pdf", samples / "type0.pdf", samples / "type3-unsupported.pdf"
report_path = samples / "text-report.json"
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


try:
    simple_bytes = simple.read_bytes()
    type0_bytes = type0.read_bytes()
    if not re.search(rb"\(AB\)\s*Tj", simple_bytes):
        raise AssertionError("Simple fixture content literal is missing")
    if b"<00410042>" not in type0_bytes:
        raise AssertionError("Type0 fixture hex string is missing")
    committed = json.loads(report_path.read_text(encoding="utf-8"))
    if committed["TextExtractionSupported"] is not True or committed["PageCount"] != 1:
        raise AssertionError("Committed text report flags/pages differ")
    if "".join(committed["Pages"][0]["Blocks"]) != "AB":
        raise AssertionError("Committed simple text differs from independent literal")

    simple_out = run([executable, "extract-pdf-text", simple])
    simple_live = json.loads(simple_out.stdout)
    if "".join(simple_live["Pages"][0]["Blocks"]) != "AB":
        raise AssertionError("CLI simple text differs")
    type0_out = run([executable, "extract-pdf-text", type0])
    type0_live = json.loads(type0_out.stdout)
    if "".join(type0_live["Pages"][0]["Blocks"]) != "Hi":
        raise AssertionError("CLI Type0 ToUnicode text differs from independent expectation")
    report["extracted"] = {"simple": "AB", "type0": "Hi"}
    unsupported_result = subprocess.run([str(executable), "extract-pdf-text", str(unsupported)], cwd=clean, env=app_env,
                                        capture_output=True, text=True, encoding="utf-8")
    if unsupported_result.returncode == 0:
        raise AssertionError("Type3 PDF was accepted for text extraction")
    report["checks"].append({"check": "Type3 refusal", "passed": True})
    report["independentTools"] = {"python": sys.version.split()[0]}
    report["passed"] = True
except Exception as error:  # noqa: BLE001
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "pdf-text-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"PDF text acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'pdf-text-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)
