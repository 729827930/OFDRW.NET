#!/usr/bin/env python3
"""Opt-in network audit of exact upstream direct coordinates and build plugins.

Fetches published POMs and their parents from Maven Central; records publisher
license declarations. Extracts only LICENSE/NOTICE/COPYING text from source JARs.
It does not resolve the transitive dependency graph or select .NET dependencies.
"""
import argparse
from datetime import datetime, timezone
import hashlib
import io
import json
import re
import urllib.error
import urllib.request
import zipfile
from pathlib import Path
import xml.etree.ElementTree as ET

NS = {"m": "http://maven.apache.org/POM/4.0.0"}
BASE = "https://repo.maven.apache.org/maven2/"


def val(node, name):
    child = node.find("m:" + name, NS)
    return child.text.strip() if child is not None and child.text else None


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--fetch", action="store_true", help="Explicitly enable public network requests")
    args = ap.parse_args()
    if not args.fetch:
        raise SystemExit("Use --fetch to request the public Maven Central audit explicitly.")
    out = Path(__file__).resolve().parent
    evidence = out / "license-evidence"
    evidence.mkdir(exist_ok=True)
    summary = json.loads((out / "summary.json").read_text())
    plugins = json.loads((out / "build-plugins.json").read_text())["plugins"]
    coordinates = {c: "direct_dependency" for c in summary["counts"]["external_direct_coordinates"]}
    for p in plugins:
        coordinates[f'{p["group_id"]}:{p["artifact_id"]}:{p["version_effective"]}'] = "build_plugin"
    cache = {}

    def get(url):
        req = urllib.request.Request(url, headers={"User-Agent": "OFDRW.NET-public-license-inventory/1"})
        with urllib.request.urlopen(req, timeout=30) as response:
            return response.read()

    def pom(group, artifact, version, chain=None):
        coordinate = f"{group}:{artifact}:{version}"
        if coordinate in cache:
            return cache[coordinate]
        if chain and coordinate in chain:
            return {"coordinate": coordinate, "status": "parent_cycle"}
        uri = f'{BASE}{group.replace(".", "/")}/{artifact}/{version}/{artifact}-{version}.pom'
        record = {"coordinate": coordinate, "source_url": uri}
        cache[coordinate] = record
        try:
            content = get(uri)
            path = evidence / "poms" / f"{group}.{artifact}-{version}.pom"
            path.parent.mkdir(exist_ok=True)
            path.write_bytes(content)
            record.update({"status": "published_pom_fetched", "sha256": hashlib.sha256(content).hexdigest(),
                           "evidence_file": path.relative_to(out).as_posix()})
            xml = ET.fromstring(content)
            record["declared_licenses"] = [{tag: val(n, tag) for tag in ["name", "url", "distribution", "comments"]}
                                           for n in xml.findall("m:licenses/m:license", NS)]
            parent = xml.find("m:parent", NS)
            if parent is not None:
                inherited = pom(val(parent, "groupId"), val(parent, "artifactId"), val(parent, "version"), (chain or []) + [coordinate])
                record["parent_coordinate"] = inherited["coordinate"]
                record["effective_licenses"] = record["declared_licenses"] or inherited.get("effective_licenses", [])
                record["license_declaration_source"] = coordinate if record["declared_licenses"] else inherited.get("license_declaration_source")
            else:
                record["effective_licenses"] = record["declared_licenses"]
                record["license_declaration_source"] = coordinate if record["declared_licenses"] else None
        except Exception as error:
            record.update({"status": "fetch_or_parse_failed", "error": str(error)})
        return record

    records = []
    for coordinate, usage in sorted(coordinates.items()):
        group, artifact, version = coordinate.split(":")
        declared = pom(group, artifact, version)
        row = {"coordinate": coordinate, "usage": usage,
               "pom_audit": declared,
               "verification_scope": "Exact publisher POM metadata and source-JAR notice text where present. Full code provenance, binary/embedded content and transitive graph not audited.",
               "source_notice_texts": [], "source_license_header_samples": [],
               "independent_license_review": "Pending; metadata is a declaration, not a full legal/provenance verification."}
        if usage == "direct_dependency":
            url = f'{BASE}{group.replace(".", "/")}/{artifact}/{version}/{artifact}-{version}-sources.jar'
            row["source_jar_url"] = url
            try:
                content = get(url)
                row["source_jar_sha256"] = hashlib.sha256(content).hexdigest()
                with zipfile.ZipFile(io.BytesIO(content)) as jar:
                    for name in jar.namelist():
                        basename = name.rsplit("/", 1)[-1]
                        if not re.match(r"^(LICENSE|NOTICE|COPYING|COPYRIGHT)([._-].*)?$", basename, re.I) or name.endswith("/"):
                            continue
                        data = jar.read(name)
                        target = evidence / "notices" / coordinate.replace(":", "_") / name
                        target.parent.mkdir(parents=True, exist_ok=True)
                        target.write_bytes(data)
                        row["source_notice_texts"].append({"jar_entry": name, "file": target.relative_to(out).as_posix(),
                                                           "sha256": hashlib.sha256(data).hexdigest(), "size_bytes": len(data)})
                    if not row["source_notice_texts"]:
                        for name in jar.namelist():
                            if not name.endswith(".java"):
                                continue
                            java = jar.read(name).decode("utf-8-sig", errors="replace")
                            header = re.match(r"\s*(/\*.*?\*/)", java, re.S)
                            if header and re.search(r"licen[cs]e|copyright", header[1], re.I):
                                data = (header[1] + "\n").encode()
                                target = evidence / "headers" / (coordinate.replace(":", "_") + ".txt")
                                target.parent.mkdir(parents=True, exist_ok=True)
                                target.write_bytes(data)
                                row["source_license_header_samples"].append({"jar_entry": name,
                                    "file": target.relative_to(out).as_posix(), "sha256": hashlib.sha256(data).hexdigest(),
                                    "scope": "One source-file license header; does not cover all archive contents."})
                                break
                row["source_notice_status"] = "Notice text extracted; SPDX interpretation requires review." if row["source_notice_texts"] else "Source JAR fetched; no matching notice entry found."
            except Exception as error:
                row["source_notice_status"] = "Source JAR fetch/parse failed: " + str(error)
                binary_url = url.replace("-sources.jar", ".jar")
                row["binary_notice_audit"] = {"source_url": binary_url, "notice_texts": []}
                try:
                    binary = get(binary_url)
                    row["binary_notice_audit"]["jar_sha256"] = hashlib.sha256(binary).hexdigest()
                    with zipfile.ZipFile(io.BytesIO(binary)) as jar:
                        for name in jar.namelist():
                            basename = name.rsplit("/", 1)[-1]
                            if not re.match(r"^(LICENSE|NOTICE|COPYING|COPYRIGHT)([._-].*)?$", basename, re.I) or name.endswith("/"):
                                continue
                            data = jar.read(name)
                            target = evidence / "binary-notices" / coordinate.replace(":", "_") / name
                            target.parent.mkdir(parents=True, exist_ok=True)
                            target.write_bytes(data)
                            row["binary_notice_audit"]["notice_texts"].append({"jar_entry": name,
                                "file": target.relative_to(out).as_posix(), "sha256": hashlib.sha256(data).hexdigest()})
                    row["binary_notice_audit"]["status"] = "Only notice text retained; binary not incorporated."
                except Exception as binary_error:
                    row["binary_notice_audit"]["status"] = "Fetch/parse failed: " + str(binary_error)
        records.append(row)
        print(coordinate, declared.get("effective_licenses"), row.get("source_notice_status", "POM-only build plugin audit"), flush=True)
    (out / "dependency-licenses.json").write_text(json.dumps({"schema_version": 1,
        "upstream_commit": summary["upstream_commit"], "audit_date_utc": datetime.now(timezone.utc).date().isoformat(),
        "direct_or_plugin_records": records, "published_pom_records": list(cache.values()),
        "limitations": ["Not a resolved transitive SBOM.", "POM declaration and source-JAR notices do not establish the license of every binary or bundled font/data file.",
                         "No third-party Java runtime or .NET replacement is incorporated by this audit.",
                         "Current upstream Java coordinates are audit inputs, not approved .NET dependencies."]}, indent=2) + "\n")


if __name__ == "__main__":
    main()
