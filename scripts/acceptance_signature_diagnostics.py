#!/usr/bin/env python3
"""Local-only OFD signature-index structural acceptance: independent ZIP/XML verifies the declared
Relative chain/index/description metadata and opaque SignedValue bytes, published
`inspect-signature-chains` reports the resolved 3-node chain without opening payload content, and a
missing Relative target refuses. No digest/signature/certificate/trust verdict, no network."""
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
samples = root / "samples" / "documents" / "signature-diagnostics"
report = {"platform": sys.platform, "workDirectory": str(work), "checks": [], "passed": False}
NS = {"o": "http://www.ofdspec.org/2016"}
MARKER = b"OPAQUE-SIGNED-VALUE-262"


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
broken = samples / "broken-relative.ofd"
committed_report = samples / "report.json"
extra_source = samples / "source-extra.ofd"
extra_report = samples / "extra-report.json"
for required in (source, broken, committed_report, extra_source, extra_report):
    if not required.is_file():
        raise AssertionError(f"Missing tracked sample {required}")

try:
    # 1) Independent OFD XML: index chain, description metadata and opaque payload presence.
    with zipfile.ZipFile(source) as archive:
        names = set(archive.namelist())
        ofd = ET.fromstring(archive.read("OFD.xml"))
        pointer = ofd.find("o:DocBody/o:Signatures", NS)
        if pointer is None or not (pointer.text or "").strip():
            raise AssertionError("Missing Signatures index pointer")
        index_part = pointer.text.strip()
        index = ET.fromstring(archive.read(index_part))
        entries = [entry for entry in index if entry.tag == "{http://www.ofdspec.org/2016}Signature"]
        relative = {entry.get("ID"): entry.get("Relative") for entry in entries}
        types = {entry.get("ID"): entry.get("Type") for entry in entries}
        if list(relative) != ["s1", "s2", "s3"] or relative != {"s1": None, "s2": "s1", "s3": "s2"}:
            raise AssertionError(f"Unexpected signature index chain {relative}")
        if types != {"s1": "Sign", "s2": "Sign", "s3": "Seal"}:
            raise AssertionError(f"Unexpected signature types {types}")
        for entry in entries:
            sid = entry.get("ID")
            description_part = "Signs/Descriptions/" + entry.get("BaseLoc").split("/")[-1]
            if description_part not in names:
                raise AssertionError(f"Missing description part {description_part}")
            description = ET.fromstring(archive.read(description_part))
            provider = description.find("o:SignedInfo/o:Provider", NS)
            if provider is None or provider.get("ProviderName") != "TEST ONLY":
                raise AssertionError("Unexpected provider metadata")
            method = description.find("o:SignedInfo/o:SignatureMethod", NS)
            date = description.find("o:SignedInfo/o:SignatureDateTime", NS)
            references = description.find("o:SignedInfo/o:References", NS)
            signed_value = description.find("o:SignedValue", NS)
            if method is None or method.text != "SM3" or date is None or references is None or signed_value is None:
                raise AssertionError("Missing declared signature method/date/references/SignedValue")
            if references.get("CheckMethod") != "SM3" or len(list(references)) != 1:
                raise AssertionError("Unexpected References metadata")
            value_part = str(Path(description_part).parent / signed_value.text)
            value_part = os.path.normpath(value_part).replace("\\", "/")
            if value_part not in names:
                raise AssertionError(f"Missing SignedValue part {value_part}")
            payload = archive.read(value_part)
            if payload != MARKER:
                raise AssertionError("Opaque SignedValue control bytes changed")
        forbidden = [name for name in names if name.lower().endswith((".pfx", ".p12", ".pem", ".key", ".cer", ".crt", ".der"))]
        if forbidden:
            raise AssertionError(f"Unexpected certificate/key-like parts {forbidden}")
    report["fixtures"] = {"signatures": len(entries), "chain": relative, "signedValueBytes": len(MARKER)}

    # 2) Published structural diagnostics: 3-node chain, no payload content, no verdict.
    inspected = run([executable, "inspect-signature-chains", source])
    payload = json.loads(inspected.stdout)
    if payload.get("CryptographicSignatureStatus") != "NOT_VERIFIED" or payload.get("StructuralChecksCompleted") is not True:
        raise AssertionError("Diagnostics report does not stay NOT_VERIFIED/structural")
    if payload.get("Signatures") != 3 or payload.get("Roots") != 1 or payload.get("MaxChainDepth") != 2:
        raise AssertionError(f"Unexpected chain summary {payload.get('Signatures')}/{payload.get('Roots')}/{payload.get('MaxChainDepth')}")
    nodes = payload.get("Nodes") or []
    depths = [node.get("ChainDepth") for node in nodes]
    bases = [node.get("BaseId") for node in nodes]
    if [node.get("Id") for node in nodes] != ["s1", "s2", "s3"] or depths != [0, 1, 2] or bases != [None, "s1", "s2"]:
        raise AssertionError(f"Unexpected chain nodes {[(n.get('Id'), n.get('ChainDepth'), n.get('BaseId')) for n in nodes]}")
    for node in nodes:
        if node.get("SignedValueDeclaredBytes") != len(MARKER):
            raise AssertionError("Declared SignedValue length differs from the opaque control bytes")
    if MARKER.decode() in inspected.stdout:
        raise AssertionError("Diagnostics unexpectedly exposed SignedValue payload content")
    forbidden_phrases = ["signature is valid", "signature valid", "verified signature", "authenticity confirmed"]
    lowered = inspected.stdout.lower()
    for phrase in forbidden_phrases:
        if phrase in lowered:
            raise AssertionError(f"Diagnostics output claims a verdict: {phrase}")
    committed = json.loads(committed_report.read_text(encoding="utf-8"))
    if committed.get("CryptographicSignatureStatus") != "NOT_VERIFIED" or committed.get("Signatures") != 3:
        raise AssertionError("Committed report disagrees with the structural outcome")
    run([executable, "inspect-signatures", source])
    report["diagnostics"] = {"signatures": payload["Signatures"], "roots": payload["Roots"], "maxDepth": payload["MaxChainDepth"],
                             "status": payload["CryptographicSignatureStatus"],
                             "markerAbsent": MARKER.decode() not in inspected.stdout}

    # 3) Missing Relative target must refuse explicitly.
    refusal = subprocess.run([str(executable), "inspect-signature-chains", str(broken)], cwd=clean, env=app_env,
                             capture_output=True, text=True, encoding="utf-8")
    if refusal.returncode == 0:
        raise AssertionError("Missing Relative target was accepted")
    report["checks"].append({"command": ["inspect-signature-chains broken-relative refusal"],
                             "exitCode": refusal.returncode, "expectedExitCode": "nonzero", "passed": True})
    report["refusal"] = {"exit": refusal.returncode}

    # 4) Uninterpreted SignedInfo subtrees are summarized without values or external access.
    with zipfile.ZipFile(extra_source) as archive:
        extra_ofd = ET.fromstring(archive.read("OFD.xml"))
        extra_pointer = extra_ofd.find("o:DocBody/o:Signatures", NS)
        if extra_pointer is None:
            raise AssertionError("Extra sample lacks Signatures pointer")
        extra_index = ET.fromstring(archive.read(extra_pointer.text.strip()))
        extra_entry = [entry for entry in extra_index if entry.tag == "{http://www.ofdspec.org/2016}Signature"][0]
        extra_description = ET.fromstring(archive.read("Signs/Descriptions/" + extra_entry.get("BaseLoc").split("/")[-1]))
        info = extra_description.find("o:SignedInfo", NS)
        if info is None:
            raise AssertionError("Extra sample lacks SignedInfo")
        field_names = [child.tag.split("}")[-1] for child in info]
        for expected_field in ("Seal", "StampAnnot", "Parameters"):
            if expected_field not in field_names:
                raise AssertionError(f"Extra sample lacks {expected_field}")
        extend = info.find("o:Provider/o:ExtendData", NS)
        if extend is None or not any("urn:ofdrw:provider:263" in str(element.tag) for element in extend.iter()):
            raise AssertionError("Extra sample lacks custom-namespace ExtendData")
        extra_xml = ET.tostring(extra_description, encoding="unicode")
        if "NEVER-OPEN" not in extra_xml:
            raise AssertionError("Extra sample lacks the non-opened URL marker text")
    inspected_extra = run([executable, "inspect-signature-chains", extra_source])
    extra_payload = json.loads(inspected_extra.stdout)
    extra_nodes = extra_payload.get("Nodes") or []
    if not extra_nodes or not extra_nodes[0].get("ExtraSummaries"):
        raise AssertionError("CLI did not report bounded ExtraSummaries")
    summary_fields = {summary.get("Field") for summary in extra_nodes[0]["ExtraSummaries"]}
    if not {"Seal", "StampAnnot", "Parameters", "Provider.ExtendData"}.issubset(summary_fields):
        raise AssertionError(f"Missing extra summary fields {summary_fields}")
    for summary in extra_nodes[0]["ExtraSummaries"]:
        if not summary.get("Name") or "Namespace" not in summary:
            raise AssertionError("Extra summary lacks bounded name/namespace")
    for secret in ("NEVER-OPEN", "URL-NOT-OPENED", "中文签章", "opaque"):
        if secret in inspected_extra.stdout:
            raise AssertionError(f"Diagnostics exposed uninterpreted field value {secret!r}")
    inspected_metadata = run([executable, "inspect-signatures", extra_source])
    if "ExtraSummaries" not in inspected_metadata.stdout:
        raise AssertionError("inspect-signatures does not expose ExtraSummaries")
    committed_extra = json.loads(extra_report.read_text(encoding="utf-8"))
    if not (committed_extra.get("Nodes") or [{}])[0].get("ExtraSummaries"):
        raise AssertionError("Committed extra report lacks ExtraSummaries")
    report["extraSummaries"] = {"fields": sorted(summary_fields),
                                "nodes": len(extra_nodes[0]["ExtraSummaries"]),
                                "valuesExposed": False}

    report["independentTools"] = {"python": sys.version.split()[0]}
    report["passed"] = True
except Exception as error:  # noqa: BLE001 - acceptance report
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "signature-diagnostics-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Signature diagnostics acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'signature-diagnostics-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)
