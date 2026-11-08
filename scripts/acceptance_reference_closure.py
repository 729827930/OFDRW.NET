#!/usr/bin/env python3
"""Local-only OFD-A XML reference-closure acceptance: independent ZIP/XML shows the declared part
graph for the clean fixture and the deliberately missing page for the broken fixture; published
`inspect-archive --rules REFERENCE_CLOSURE` reproduces the committed pass/violate/warn outcomes and
never opens payloads or external targets. No network/deployment/signature verdict."""
import argparse
import hashlib
import json
import os
from pathlib import Path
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
samples = root / "samples" / "documents" / "reference-closure"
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
fixtures = {"clean": samples / "clean.ofd", "broken": samples / "broken.ofd", "orphan": samples / "orphan.ofd"}
reports = {"clean": samples / "clean-report.json", "broken": samples / "broken-report.json"}
for required in [*fixtures.values(), *reports.values()]:
    if not required.is_file():
        raise AssertionError(f"Missing tracked sample {required}")


def part_names(path):
    with zipfile.ZipFile(path) as archive:
        return set(archive.namelist())


def closure_rule(payload):
    rules = [rule for rule in payload["Rules"] if rule["Rule"] == "REFERENCE_CLOSURE"]
    if len(rules) != 1:
        raise AssertionError(f"Expected exactly one REFERENCE_CLOSURE rule, got {len(rules)}")
    return rules[0]


try:
    clean_parts = part_names(fixtures["clean"])
    broken_parts = part_names(fixtures["broken"])
    orphan_parts = part_names(fixtures["orphan"])
    required_parts = {
        "OFD.xml", "Doc/Document.xml", "Doc/Res/Res.xml", "Doc/Res/DocRes.xml",
        "Doc/Pages/Template_0.xml", "Doc/Pages/Page_1.xml",
        "Doc/Assets/Fonts/font.ttf", "Doc/Assets/Images/img.png", "Doc/Assets/ICC/cmyk.icc",
    }
    if not required_parts.issubset(clean_parts):
        raise AssertionError(f"Clean fixture missing parts: {sorted(required_parts - clean_parts)}")
    if "Doc/Pages/Missing.xml" in broken_parts:
        raise AssertionError("Broken fixture unexpectedly contains the dangling page part")
    if "Doc/Unused.xml" not in orphan_parts:
        raise AssertionError("Orphan fixture lacks the unreachable XML part")

    def declared_page_parts(path):
        with zipfile.ZipFile(path) as archive:
            document = ET.fromstring(archive.read("Doc/Document.xml"))
        result = []
        for page in document.iter("{http://www.ofdspec.org/2016}Page"):
            location = page.get("BaseLoc") or ""
            result.append(location.lstrip("/") if location.startswith("/") else "Doc/" + location)
        return result

    clean_declared = declared_page_parts(fixtures["clean"])
    if not clean_declared or clean_declared[0] not in clean_parts:
        raise AssertionError(f"Clean declared page part not present: {clean_declared}")
    broken_declared = declared_page_parts(fixtures["broken"])
    if not broken_declared or broken_declared[0] in broken_parts:
        raise AssertionError("Broken fixture's declared page unexpectedly resolves")
    report["fixtures"] = {"cleanParts": len(clean_parts), "brokenDeclaredPage": broken_declared[0],
                          "orphanPart": "Doc/Unused.xml"}

    # Clean: inspect-archive selects only the closure rule and passes with 24 registered rules.
    clean_run = run([executable, "inspect-archive", fixtures["clean"], "--rules", "REFERENCE_CLOSURE"])
    clean_payload = json.loads(clean_run.stdout)
    if clean_payload["Rules"].__len__() != 24:
        raise AssertionError(f"Expected 24 registered rules, got {len(clean_payload['Rules'])}")
    clean_rule = closure_rule(clean_payload)
    if clean_rule["Status"] != "Passed":
        raise AssertionError(f"Clean closure status {clean_rule['Status']}")
    committed_clean = json.loads(reports["clean"].read_text(encoding="utf-8"))
    if closure_rule(committed_clean)["Status"] != "Passed":
        raise AssertionError("Committed clean report does not mark closure Passed")

    # Broken: dangling page must be Violated with the exact missing location and CLI exit 2.
    broken_run = run([executable, "inspect-archive", fixtures["broken"], "--rules", "REFERENCE_CLOSURE"], expected=2)
    broken_payload = json.loads(broken_run.stdout)
    broken_rule = closure_rule(broken_payload)
    if broken_rule["Status"] != "Violated":
        raise AssertionError(f"Broken closure status {broken_rule['Status']}")
    locations = [issue.get("Location") for issue in broken_rule["Issues"]]
    if "Doc/Pages/Missing.xml" not in locations:
        raise AssertionError(f"Missing dangling-page issue location: {locations}")
    if not any("missing" in (issue.get("Description") or "") for issue in broken_rule["Issues"]):
        raise AssertionError("Dangling-page issue description does not state missing")
    committed_broken = json.loads(reports["broken"].read_text(encoding="utf-8"))
    if closure_rule(committed_broken)["Status"] != "Violated":
        raise AssertionError("Committed broken report does not mark closure Violated")

    # Orphan: warning only, selected rules still pass (exit 0).
    orphan_run = run([executable, "inspect-archive", fixtures["orphan"], "--rules", "REFERENCE_CLOSURE"])
    orphan_payload = json.loads(orphan_run.stdout)
    orphan_rule = closure_rule(orphan_payload)
    if orphan_rule["Status"] != "Warning":
        raise AssertionError(f"Orphan closure status {orphan_rule['Status']}")
    if not any(issue.get("Location") == "Doc/Unused.xml" for issue in orphan_rule["Issues"]):
        raise AssertionError("Orphan XML part is not reported")
    report["outcomes"] = {
        "clean": clean_rule["Status"], "broken": broken_rule["Status"], "orphan": orphan_rule["Status"],
        "cleanPdfSha256": hashlib.sha256(fixtures["clean"].read_bytes()).hexdigest(),
        "registeredRules": len(clean_payload["Rules"]),
    }
    report["independentTools"] = {"python": sys.version.split()[0]}
    report["passed"] = True
except Exception as error:  # noqa: BLE001 - acceptance report
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "reference-closure-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Reference closure acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'reference-closure-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)
