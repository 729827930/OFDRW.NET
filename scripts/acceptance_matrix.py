#!/usr/bin/env python3
"""Published-artifact platform acceptance matrix for recent OFDRW.NET capability increments.

Runs the published CLI from an isolated HOME/temp directory with an empty PATH twice, exercises
committed sample documents for URI actions, stamp annotations, extensions/versions, header RowSpan,
cluster regions, unsupported actions, OFD-A reference closure, signature chain diagnostics,
signature digest chains (single and multi-document), and independently validates input ZIP/XML plus
generated PDF/SVG/HTML/JSON. No new API claims; no network, deployment or package publication."""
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
parser.add_argument("--published", required=True)
parser.add_argument("--work-dir", required=True, help="Must not already exist")
parser.add_argument("--dotnet-root", required=True)
args = parser.parse_args()
root = Path(__file__).resolve().parent.parent
published = Path(args.published).resolve()
work = Path(args.work_dir).resolve()
if work.exists():
    parser.error("--work-dir must not already exist")
work.mkdir(parents=True)
executable = published / ("Ofdrw.Cli.exe" if os.name == "nt" else "Ofdrw.Cli")
samples = root / "samples" / "documents"
report = {"platform": sys.platform, "published": str(executable), "workDirectory": str(work), "runs": [], "checks": [], "passed": False}
NS = {"o": "http://www.ofdspec.org/2016"}


def sha_bytes(data):
    return hashlib.sha256(data).hexdigest()


def environment(run_root):
    home = run_root / "home"
    temp = run_root / "tmp"
    home.mkdir()
    temp.mkdir()
    (run_root / "empty-path").mkdir()
    env = {
        "DOTNET_ROOT": str(Path(args.dotnet_root).resolve()),
        "DOTNET_CLI_HOME": str(home / ".dotnet"),
        "PATH": str(run_root / "empty-path"),
        "HOME": str(home),
        "USERPROFILE": str(home),
        "TMP": str(temp),
        "TEMP": str(temp),
        "LANG": "C.UTF-8",
        "LC_ALL": "C.UTF-8",
        "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
        "DOTNET_GENERATE_ASPNET_CERTIFICATE": "false",
    }
    if os.name == "nt":
        env["SystemRoot"] = os.environ["SystemRoot"]
        env["LOCALAPPDATA"] = str(home / "AppData" / "Local")
    return env


def run(run_root, env, argv, expected):
    result = subprocess.run([str(executable), *map(str, argv)], cwd=run_root, env=env, capture_output=True, text=True, encoding="utf-8")
    if result.returncode != expected:
        raise AssertionError(f"unexpected exit {result.returncode} (expected {expected}) for {argv}\nstdout={result.stdout[-2000:]}\nstderr={result.stderr[-2000:]}")
    return result


def archive_integrity(path):
    with zipfile.ZipFile(path) as archive:
        if archive.testzip() is not None:
            raise AssertionError(f"ZIP CRC failure in {path}")
        xml_parts = [name for name in archive.namelist() if name.lower().endswith(".xml")]
        for name in xml_parts:
            ET.fromstring(archive.read(name))
        return len(xml_parts), len(archive.namelist())


def pdf_check(path):
    data = Path(path).read_bytes()
    if not data.startswith(b"%PDF-"):
        raise AssertionError(f"not a PDF: {path}")
    pages = data.decode("latin-1").count("/Type /Page ")
    if pages < 1:
        raise AssertionError(f"PDF has no page objects: {path}")
    return pages


def svg_check(path):
    parsed = ET.parse(path)
    if not parsed.getroot().tag.endswith("svg"):
        raise AssertionError(f"not an SVG: {path}")
    return len(list(parsed.iter()))


def html_check(path):
    text = Path(path).read_text(encoding="utf-8")
    if "<html" not in text or "</html>" not in text:
        raise AssertionError(f"not a complete HTML document: {path}")
    return len(text)


def rule_status(payload, rule):
    found = [item for item in payload.get("Rules", []) if item.get("Rule") == rule]
    if len(found) != 1:
        raise AssertionError(f"expected exactly one {rule} rule")
    return found[0].get("Status")


def check_archive(payload, expected_status):
    status = rule_status(payload, "REFERENCE_CLOSURE")
    if status != expected_status:
        raise AssertionError(f"REFERENCE_CLOSURE status {status} != {expected_status}")
    return status


def check_links(payload):
    if not isinstance(payload, list):
        raise AssertionError("inspect-links JSON is not an array")
    return len(payload)


def check_signature_chains(payload):
    if payload.get("CryptographicSignatureStatus") != "NOT_VERIFIED" or payload.get("Signatures") != 3:
        raise AssertionError("signature chain summary is not NOT_VERIFIED/3")
    if [node.get("ChainDepth") for node in payload.get("Nodes") or []] != [0, 1, 2]:
        raise AssertionError("signature chain depths are unexpected")
    return payload["Signatures"]


def check_signature_extra(payload):
    total = sum(len(node.get("ExtraSummaries") or []) for node in payload.get("Nodes") or [])
    if total < 10:
        raise AssertionError("extra summaries missing")
    return total


def check_signature_metadata(payload):
    values = payload.get("Signatures") or []
    if len(values) != 3:
        raise AssertionError("metadata signatures missing")
    return len(values)


def check_digest(payload, expected_match, expected_count):
    if payload.get("AllListedDigestsMatch") is not expected_match:
        raise AssertionError(f"AllListedDigestsMatch != {expected_match}")
    if payload.get("CryptographicSignatureStatus") != "NOT_VERIFIED":
        raise AssertionError("digest report did not stay NOT_VERIFIED")
    if payload.get("SignatureCount") != expected_count:
        raise AssertionError(f"SignatureCount != {expected_count}")
    return expected_count


def build_cases():
    uri = samples / "uri-actions"
    stamp = samples / "stamp-annotations"
    extensions = samples / "extensions-versions"
    rowspan = samples / "header-rowspan"
    cluster = samples / "cluster-regions"
    unsupported = samples / "unsupported-actions"
    closure = samples / "reference-closure"
    diagnostics = samples / "signature-diagnostics"
    digests = samples / "signature-digest-chains"
    overlap = samples / "overlap-cluster-text"
    multiheader = samples / "multi-header-table"
    cases = []

    def add(cid, argv, expected=0, output=None, reference=None, validator=None, stdout_validator=None):
        cases.append({"id": cid, "argv": list(argv), "expected": expected, "output": output,
                      "reference": None if reference is None else str(reference), "validator": validator,
                      "stdout_validator": stdout_validator})

    add("uri-convert-pdf", ["convert-pdf", uri / "source.ofd", "uri-flat.pdf"], output="uri-flat.pdf", reference=uri / "flat.pdf", validator=pdf_check)
    add("uri-export-svg-omit", ["export-svg", uri / "source.ofd", "1", "2", "uri-omitted.svg", "--omit-object-links"], output="uri-omitted.svg", reference=uri / "omitted.svg", validator=svg_check)
    add("uri-inspect-links", ["inspect-links", uri / "source.ofd"], stdout_validator=check_links)
    add("stamp-convert-pdf", ["convert-pdf", stamp / "source.ofd", "stamp-flat.pdf", "--flatten-annotations"], output="stamp-flat.pdf", reference=stamp / "flat.pdf", validator=pdf_check)
    add("stamp-export-svg-1", ["export-svg", stamp / "source.ofd", "1", "2", "stamp-1.svg", "--flatten-annotations"], output="stamp-1.svg", reference=stamp / "page-1.svg", validator=svg_check)
    add("stamp-export-svg-2", ["export-svg", stamp / "source.ofd", "2", "2", "stamp-2.svg", "--flatten-annotations"], output="stamp-2.svg", reference=stamp / "page-2.svg", validator=svg_check)
    add("extensions-convert-pdf", ["convert-pdf", extensions / "source.ofd", "extensions-flat.pdf", "--omit-document-extensions"], output="extensions-flat.pdf", reference=extensions / "source.pdf", validator=pdf_check)
    add("extensions-export-svg", ["export-svg", extensions / "source.ofd", "1", "2", "extensions-1.svg", "--omit-document-extensions"], output="extensions-1.svg", reference=extensions / "page-1.svg", validator=svg_check)
    add("extensions-export-html", ["export-html", extensions / "source.ofd", "extensions.html", "--pages", "1", "--omit-document-extensions"], output="extensions.html", validator=html_check)
    add("rowspan-convert-pdf", ["convert-pdf", rowspan / "source.ofd", "rowspan-flat.pdf"], output="rowspan-flat.pdf", reference=rowspan / "source.pdf", validator=pdf_check)
    add("rowspan-export-svg", ["export-svg", rowspan / "source.ofd", "1", "2", "rowspan-1.svg"], output="rowspan-1.svg", reference=rowspan / "page-1.svg", validator=svg_check)
    add("cluster-convert-pdf", ["convert-pdf", cluster / "source.ofd", "cluster-flat.pdf"], output="cluster-flat.pdf", reference=cluster / "source.pdf", validator=pdf_check)
    add("unsupported-convert-pdf", ["convert-pdf", unsupported / "source.ofd", "unsupported-flat.pdf"], output="unsupported-flat.pdf", reference=unsupported / "flat.pdf", validator=pdf_check)
    add("unsupported-export-svg", ["export-svg", unsupported / "source.ofd", "1", "2", "unsupported-1.svg"], output="unsupported-1.svg", reference=unsupported / "page-1.svg", validator=svg_check)
    add("overlap-convert-pdf", ["convert-pdf", overlap / "source.ofd", "overlap-flat.pdf"], output="overlap-flat.pdf", reference=overlap / "source.pdf", validator=pdf_check)
    add("multiheader-convert-pdf", ["convert-pdf", multiheader / "source.ofd", "multiheader-flat.pdf"], output="multiheader-flat.pdf", reference=multiheader / "source.pdf", validator=pdf_check)
    add("closure-clean", ["inspect-archive", closure / "clean.ofd", "--rules", "REFERENCE_CLOSURE"], stdout_validator=lambda p: check_archive(p, "Passed"))
    add("closure-broken", ["inspect-archive", closure / "broken.ofd", "--rules", "REFERENCE_CLOSURE"], expected=2, stdout_validator=lambda p: check_archive(p, "Violated"))
    add("closure-orphan", ["inspect-archive", closure / "orphan.ofd", "--rules", "REFERENCE_CLOSURE"], stdout_validator=lambda p: check_archive(p, "Warning"))
    add("sigchain-diagnostics", ["inspect-signature-chains", diagnostics / "source.ofd"], stdout_validator=check_signature_chains)
    add("sigchain-extra", ["inspect-signature-chains", diagnostics / "source-extra.ofd"], stdout_validator=check_signature_extra)
    add("sigchain-broken", ["inspect-signature-chains", diagnostics / "broken-relative.ofd"], expected=1)
    add("sigchain-metadata", ["inspect-signatures", diagnostics / "source.ofd"], stdout_validator=check_signature_metadata)
    add("digest-chain-ok", ["compare-signature-reference-digests", digests / "source.ofd"], stdout_validator=lambda p: check_digest(p, True, 2))
    add("digest-chain-mismatch", ["compare-signature-reference-digests", digests / "mismatch.ofd"], expected=2, stdout_validator=lambda p: check_digest(p, False, 2))
    add("digest-chain-broken", ["compare-signature-reference-digests", digests / "broken-relative.ofd"], expected=1)
    add("digest-multi-doc-2", ["compare-signature-reference-digests", digests / "multi-doc.ofd", "2"], stdout_validator=lambda p: check_digest(p, True, 2))
    add("digest-multi-doc-alias", ["compare-signature-reference-digests", digests / "multi-doc-alias.ofd", "1"], expected=1)
    add("digest-multi-doc-out-of-range", ["compare-signature-reference-digests", digests / "multi-doc.ofd", "3"], expected=1)
    return cases


def validate_inputs(cases):
    inputs = sorted({str(case["argv"][1]) for case in cases if len(case["argv"]) > 1 and str(case["argv"][1]).endswith(".ofd")})
    observations = []
    for path in inputs:
        if not Path(path).is_file():
            raise AssertionError(f"missing matrix input {path}")
        xml_parts, entries = archive_integrity(path)
        observations.append({"sample": str(Path(path).relative_to(root)), "xmlParts": xml_parts, "entries": entries})
    report["independentInputs"] = observations
    report["distinctInputs"] = len(observations)
    return observations


try:
    if not executable.is_file():
        raise AssertionError(f"published executable missing: {executable}")
    cases = build_cases()
    validate_inputs(cases)
    baseline = {}
    for run_number in (1, 2):
        run_root = work / f"run-{run_number}"
        run_root.mkdir()
        env = environment(run_root)
        run_hashes = {}
        run_checks = []
        for case in cases:
            result = run(run_root, env, case["argv"], case["expected"])
            record = {"id": case["id"], "exit": result.returncode, "expectedExit": case["expected"]}
            if case["stdout_validator"] is not None:
                payload = json.loads(result.stdout)
                record["stdoutValidated"] = case["stdout_validator"](payload)
                run_hashes[case["id"]] = sha_bytes(result.stdout.encode("utf-8"))
            elif case["output"] is not None:
                output = run_root / case["output"]
                if not output.is_file():
                    raise AssertionError(f"expected output not created: {output}")
                run_hashes[case["id"]] = sha_bytes(output.read_bytes())
                if case["validator"] is not None:
                    record["validated"] = case["validator"](output)
                if case["reference"] is not None:
                    reference = Path(case["reference"])
                    if not reference.is_file():
                        raise AssertionError(f"missing committed reference {reference}")
                    if output.read_bytes() != reference.read_bytes():
                        raise AssertionError(f"output bytes differ from committed reference: {case['id']}")
                    record["referenceMatch"] = True
            record["run"] = run_number
            run_checks.append(record)
        if run_number == 1:
            baseline = run_hashes
        else:
            differing = sorted(case_id for case_id in baseline if baseline[case_id] != run_hashes.get(case_id))
            if differing:
                raise AssertionError(f"matrix outputs differ between isolated runs: {differing}")
        report["runs"].append({"run": run_number, "checks": len(run_checks), "hashedOutputs": len(run_hashes)})
        report["checks"].extend(run_checks)
    report["capabilities"] = sorted({check["id"].split("-")[0] for check in report["checks"]})
    report["deterministicIsolatedRuns"] = True
    report["emptyPath"] = True
    report["isolatedHomeAndTemp"] = True
    report["independentTools"] = {"python": sys.version.split()[0], "zipfile": "stdlib", "xml": "stdlib"}
    report["passed"] = True
except Exception as error:  # noqa: BLE001 - matrix report
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "acceptance-matrix.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Acceptance matrix {'passed' if report.get('passed') else 'failed'}: {work / 'acceptance-matrix.json'}")
    if not report.get("passed"):
        sys.exit(1)
