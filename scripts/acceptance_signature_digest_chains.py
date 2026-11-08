#!/usr/bin/env python3
"""Local-only resolved-Relative signature reference digest acceptance: independent Python recomputes
SHA256 over the package payload declared by each chained signature, published
`compare-signature-reference-digests` reports per-signature chain depths and matching flags while
staying NOT_VERIFIED, and mismatch/missing-Relative outcomes exit as declared. No signature or
certificate verification, no SignedValue content read, no network."""
import argparse
import base64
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
samples = root / "samples" / "documents" / "signature-digest-chains"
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
mismatch = samples / "mismatch.ofd"
broken = samples / "broken-relative.ofd"
committed_report = samples / "report.json"
multi_source = samples / "multi-doc.ofd"
multi_alias = samples / "multi-doc-alias.ofd"
multi_report = samples / "multi-doc-report.json"
for required in (source, mismatch, broken, committed_report, multi_source, multi_alias, multi_report):
    if not required.is_file():
        raise AssertionError(f"Missing tracked sample {required}")

try:
    # 1) Independent OFD XML + SHA256 recomputation for the resolved chain.
    with zipfile.ZipFile(source) as archive:
        names = set(archive.namelist())
        ofd = ET.fromstring(archive.read("OFD.xml"))
        pointer = ofd.find("o:DocBody/o:Signatures", NS)
        if pointer is None or not (pointer.text or "").strip():
            raise AssertionError("Missing Signatures index pointer")
        index = ET.fromstring(archive.read(pointer.text.strip()))
        entries = [entry for entry in index if entry.tag == "{http://www.ofdspec.org/2016}Signature"]
        chain = {entry.get("ID"): entry.get("Relative") for entry in entries}
        if chain != {"s1": None, "s2": "s1"}:
            raise AssertionError(f"Unexpected chain {chain}")
        verified = []
        for entry in entries:
            sid = entry.get("ID")
            description_part = "Signs/Descriptions/" + entry.get("BaseLoc").split("/")[-1]
            description = ET.fromstring(archive.read(description_part))
            references = description.find("o:SignedInfo/o:References", NS)
            if references is None or references.get("CheckMethod") != "SHA256":
                raise AssertionError("Missing SHA256 References declaration")
            reference = references.find("o:Reference", NS)
            file_ref = reference.get("FileRef")
            if not file_ref.startswith("/"):
                raise AssertionError("FileRef is not canonical absolute")
            payload = archive.read(file_ref.lstrip("/"))
            expected = base64.b64decode(reference.find("o:CheckValue", NS).text)
            actual = hashlib.sha256(payload).digest()
            if expected != actual:
                raise AssertionError(f"Declared digest for {sid} does not match the payload bytes")
            verified.append(sid)
        if verified != ["s1", "s2"]:
            raise AssertionError(f"Unexpected verified ids {verified}")
        forbidden = [name for name in names if name.lower().endswith((".pfx", ".p12", ".pem", ".key", ".cer", ".crt", ".der"))]
        if forbidden:
            raise AssertionError(f"Unexpected certificate/key-like parts {forbidden}")
    report["fixtures"] = {"signatures": len(entries), "chain": chain, "sha256Verified": verified}

    # 2) Published chain comparison matches with resolved depths and NOT_VERIFIED.
    compared = run([executable, "compare-signature-reference-digests", source])
    payload = json.loads(compared.stdout)
    if payload.get("AllListedDigestsMatch") is not True or payload.get("CryptographicSignatureStatus") != "NOT_VERIFIED":
        raise AssertionError(f"Unexpected comparison outcome {payload.get('AllListedDigestsMatch')}/{payload.get('CryptographicSignatureStatus')}")
    if payload.get("SignatureCount") != 2 or payload.get("Roots") != 1 or payload.get("MaxChainDepth") != 1:
        raise AssertionError(f"Unexpected chain summary {payload.get('SignatureCount')}/{payload.get('Roots')}/{payload.get('MaxChainDepth')}")
    results = payload.get("Results") or []
    if [result.get("SignatureId") for result in results] != ["s1", "s2"] or [result.get("ChainDepth") for result in results] != [0, 1]:
        raise AssertionError(f"Unexpected per-signature results {results}")
    if [result.get("Relative") for result in results] != [None, "s1"]:
        raise AssertionError("Relative metadata missing from results")
    committed = json.loads(committed_report.read_text(encoding="utf-8"))
    if committed.get("AllListedDigestsMatch") is not True or committed.get("MaxChainDepth") != 1:
        raise AssertionError("Committed report disagreements with the live success outcome")
    report["success"] = {"signatureCount": payload["SignatureCount"], "roots": payload["Roots"],
                         "maxChainDepth": payload["MaxChainDepth"], "status": payload["CryptographicSignatureStatus"]}

    # 3) Mismatch exits2 with a false aggregate; missing Relative refuses nonzero.
    mismatched = subprocess.run([str(executable), "compare-signature-reference-digests", str(mismatch)], cwd=clean, env=app_env,
                                capture_output=True, text=True, encoding="utf-8")
    if mismatched.returncode != 2:
        raise AssertionError(f"Mismatch comparison exit {mismatched.returncode}, expected2")
    mismatch_payload = json.loads(mismatched.stdout)
    if mismatch_payload.get("AllListedDigestsMatch") is not False or mismatch_payload.get("CryptographicSignatureStatus") != "NOT_VERIFIED":
        raise AssertionError("Mismatch did not report false/NOT_VERIFIED")
    broken_run = subprocess.run([str(executable), "compare-signature-reference-digests", str(broken)], cwd=clean, env=app_env,
                                capture_output=True, text=True, encoding="utf-8")
    if broken_run.returncode == 0:
        raise AssertionError("Missing Relative target was accepted by digest comparison")
    report["checks"].append({"command": ["compare mismatch exit2 / missing-relative refusal"],
                             "exitCode": mismatched.returncode, "expectedExitCode": 2, "passed": True})
    report["refusals"] = {"mismatchExit": mismatched.returncode, "brokenRelativeExit": broken_run.returncode}

    # 4) Comparison output is metadata-only: no SignedValue bytes markers or verdict phrases.
    for secret in ("NOT-A-SIGNATURE", "OPAQUE-SIGNED-VALUE"):
        if secret in compared.stdout:
            raise AssertionError(f"Comparison exposed opaque marker {secret!r}")
    for phrase in ("signature is valid", "signature valid", "authenticity confirmed"):
        if phrase in compared.stdout.lower():
            raise AssertionError(f"Comparison output claims a verdict: {phrase}")

    # 5) Multi-document scope: selected document only, cross-document aliasing refuses.
    with zipfile.ZipFile(multi_source) as archive:
        multi_ofd = ET.fromstring(archive.read("OFD.xml"))
        bodies = multi_ofd.findall("o:DocBody", NS)
        if len(bodies) != 2:
            raise AssertionError(f"Expected two document bodies, got {len(bodies)}")
        pointers = [body.find("o:Signatures", NS).text.strip() for body in bodies]
        if pointers[0] == pointers[1]:
            raise AssertionError("Multi-document sample unexpectedly shares an index pointer")
        second_index = ET.fromstring(archive.read(pointers[1]))
        second_entries = [entry for entry in second_index if entry.tag == "{http://www.ofdspec.org/2016}Signature"]
        if [entry.get("ID") for entry in second_entries] != ["b1", "b2"]:
            raise AssertionError("Unexpected second-document signature ids")
        for entry in second_entries:
            description = ET.fromstring(archive.read("Doc1/Signs/Descriptions/" + entry.get("BaseLoc").split("/")[-1]))
            reference = description.find("o:SignedInfo/o:References/o:Reference", NS)
            payload = archive.read(reference.get("FileRef").lstrip("/"))
            if base64.b64decode(reference.find("o:CheckValue", NS).text) != hashlib.sha256(payload).digest():
                raise AssertionError("Second-document declared digest does not match its payload")
    second_run = run([executable, "compare-signature-reference-digests", multi_source, "2"])
    second_payload = json.loads(second_run.stdout)
    if second_payload.get("SignatureCount") != 2 or second_payload.get("CryptographicSignatureStatus") != "NOT_VERIFIED":
        raise AssertionError("Unexpected second-document comparison summary")
    if [result.get("SignatureId") for result in second_payload.get("Results") or []] != ["b1", "b2"]:
        raise AssertionError("Second-document comparison selected wrong signatures")
    run([executable, "compare-signature-reference-digests", multi_source, "1"])
    alias_run = subprocess.run([str(executable), "compare-signature-reference-digests", str(multi_alias), "1"], cwd=clean, env=app_env,
                               capture_output=True, text=True, encoding="utf-8")
    if alias_run.returncode == 0:
        raise AssertionError("Cross-document signature part alias was accepted")
    out_of_range = subprocess.run([str(executable), "compare-signature-reference-digests", str(multi_source), "3"], cwd=clean, env=app_env,
                                  capture_output=True, text=True, encoding="utf-8")
    if out_of_range.returncode == 0:
        raise AssertionError("Out-of-range document number was accepted")
    committed_multi = json.loads(multi_report.read_text(encoding="utf-8"))
    if committed_multi.get("SignatureCount") != 2 or committed_multi.get("CryptographicSignatureStatus") != "NOT_VERIFIED":
        raise AssertionError("Committed multi-document report disagrees")
    report["multiDocument"] = {"documents": len(bodies), "secondIds": ["b1", "b2"],
                               "aliasExit": alias_run.returncode, "outOfRangeExit": out_of_range.returncode}

    report["independentTools"] = {"python": sys.version.split()[0]}
    report["passed"] = True
except Exception as error:  # noqa: BLE001 - acceptance report
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "signature-digest-chains-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Signature digest-chain acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'signature-digest-chains-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)
