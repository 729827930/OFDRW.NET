#!/usr/bin/env python3
"""Regenerate a source/POM inventory from the exact public upstream checkout.

No builds, dependency resolution, network requests, or writes to upstream occur.
Migration status is deliberately conservative: per-file overrides require review.
"""
import argparse
import csv
import hashlib
import json
import re
import subprocess
from pathlib import Path
import xml.etree.ElementTree as ET

PIN = "cfff87a210109080fbdf2bdf4025da5c3a70d3a3"
NS = {"m": "http://maven.apache.org/POM/4.0.0"}


def value(node, path, default=None):
    child = node.find("/".join("m:" + part for part in path.split("/")), NS)
    return child.text.strip() if child is not None and child.text else default


def local(tag):
    return tag.split("}")[-1]


def tree(node):
    return {"tag": local(node.tag), "text": (node.text or "").strip(),
            "attributes": node.attrib, "children": [tree(c) for c in node]}


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--upstream", required=True, type=Path)
    args = ap.parse_args()
    upstream = args.upstream.resolve()
    output = Path(__file__).resolve().parent
    actual = subprocess.check_output(["git", "-C", str(upstream), "rev-parse", "HEAD"], text=True).strip()
    if actual != PIN:
        raise SystemExit(f"Refusing inventory: expected {PIN}, got {actual}")
    dirty = subprocess.check_output(["git", "-C", str(upstream), "status", "--porcelain", "--untracked-files=no"], text=True).strip()
    if dirty:
        raise SystemExit("Refusing inventory: pinned upstream has tracked modifications.")
    root = ET.parse(upstream / "pom.xml").getroot()
    version = value(root, "version")
    modules = [n.text.strip() for n in root.findall("m:modules/m:module", NS)]
    root_props = {local(n.tag): (n.text or "").strip() for n in root.findall("m:properties/*", NS)}
    root_props.update({"project.version": version, "pom.version": version,
                       "project.groupId": value(root, "groupId"), "project.artifactId": value(root, "artifactId")})
    managed = {}
    for dep in root.findall("m:dependencyManagement/m:dependencies/m:dependency", NS):
        managed[(value(dep, "groupId"), value(dep, "artifactId"))] = dep
    override_path = output / "migration-status.json"
    overrides = json.loads(override_path.read_text()) if override_path.exists() else {"files": {}, "modules": {}}
    files, tests, resources, module_rows, dependencies, poms, plugins, provenance = [], [], [], [], [], [], [], []

    def expand(text, props):
        if text is None:
            return None
        for _ in range(20):
            expanded = re.sub(r"\$\{([^}]+)\}", lambda m: props.get(m[1], m[0]), text)
            if expanded == text:
                return text
            text = expanded
        return text

    for pom in [upstream / "pom.xml"] + [upstream / m / "pom.xml" for m in modules]:
        doc = ET.parse(pom).getroot()
        source = pom.relative_to(upstream).as_posix()
        module = value(doc, "artifactId")
        props = dict(root_props)
        props.update({local(n.tag): (n.text or "").strip() for n in doc.findall("m:properties/*", NS)})
        props["project.artifactId"] = module
        profile_rows = []
        for profile in doc.findall("m:profiles/m:profile", NS):
            profile_rows.append(tree(profile))
        poms.append({"path": source, "sha256": sha(pom), "artifact_id": module,
                     "group_id": value(doc, "groupId", root_props["project.groupId"]),
                     "version_declared": value(doc, "version"), "version_effective": version,
                     "parent": tree(doc.find("m:parent", NS)) if doc.find("m:parent", NS) is not None else None,
                     "packaging": value(doc, "packaging", "jar"),
                     "properties_declared": {local(n.tag): (n.text or "").strip() for n in doc.findall("m:properties/*", NS)},
                     "properties_effective": {k: expand(v, props) for k, v in props.items()},
                     "profiles": profile_rows, "xml_tree": tree(doc)})

        def visit(node, ancestry, active_props):
            current = ancestry + [local(node.tag)]
            if local(node.tag) == "profile":
                active_props = dict(active_props)
                active_props.update({local(n.tag): (n.text or "").strip() for n in node.findall("m:properties/*", NS)})
            if local(node.tag) == "dependency":
                group = value(node, "groupId")
                artifact = value(node, "artifactId")
                inherited = managed.get((group, artifact))
                raw_version = value(node, "version")
                raw_scope = value(node, "scope")
                managed_version = value(inherited, "version") if inherited is not None else None
                managed_scope = value(inherited, "scope") if inherited is not None else None
                kind = "plugin_dependency" if "plugin" in ancestry else "managed_dependency" if "dependencyManagement" in ancestry else "direct_dependency"
                dependencies.append({"pom": source, "module": module, "kind": kind,
                                     "xml_path": "/" + "/".join(current),
                                     "profile": "profile" in ancestry,
                                     "group_id": group, "artifact_id": artifact,
                                     "version_declared": raw_version,
                                     "version_effective": expand(raw_version or managed_version, active_props),
                                     "version_source": "declared" if raw_version else "root_dependency_management" if managed_version else "unresolved",
                                     "scope_declared": raw_scope,
                                     "scope_effective": raw_scope or managed_scope or "compile",
                                     "scope_source": "declared" if raw_scope else "root_dependency_management" if managed_scope else "maven_default",
                                     "optional": value(node, "optional", "false"),
                                     "type": value(node, "type", "jar"), "classifier": value(node, "classifier"),
                                     "system_path": value(node, "systemPath"),
                                     "exclusions": [{"group_id": value(x, "groupId"), "artifact_id": value(x, "artifactId")} for x in node.findall("m:exclusions/m:exclusion", NS)],
                                     "internal": group == "org.ofdrw", "xml_tree": tree(node)})
            if local(node.tag) == "plugin":
                plugins.append({"pom": source, "group_id": value(node, "groupId", "org.apache.maven.plugins"),
                                "artifact_id": value(node, "artifactId"),
                                "version_declared": value(node, "version"),
                                "version_effective": expand(value(node, "version"), active_props),
                                "xml_path": "/" + "/".join(current), "xml_tree": tree(node)})
            for child in node:
                visit(child, current, active_props)
        visit(doc, [], props)

    for module in modules:
        module_path = upstream / module
        for flavor, collection in [("main", files), ("test", tests)]:
            for path in sorted((module_path / f"src/{flavor}/java").rglob("*.java")):
                content = path.read_text(encoding="utf-8-sig")
                package = re.search(r"^\s*package\s+([\w.]+)\s*;", content, re.M)
                # Declarative names are hints, not a Java parser or public API parity claim.
                without_comments = re.sub(r"/\*.*?\*/|//[^\n]*", "", content, flags=re.S)
                declarations = re.findall(r"\b(class|interface|enum|record)\s+([A-Za-z_$][\w$]*)", without_comments)
                relative = path.relative_to(upstream).as_posix()
                row = {"module": module, "path": relative, "sha256": sha(path),
                       "package": package[1] if package else None, "file_type_name": path.stem,
                       "qualified_file_type": f"{package[1]}.{path.stem}" if package else path.stem,
                       "declaration_name_hints": [{"kind": k, "name": n} for k, n in declarations]}
                if flavor == "main":
                    row.update({"status": "Pending", "target": None,
                                "notes": "No upstream class/API parity claimed."})
                    row.update(overrides.get("files", {}).get(relative, {}))
                    hints = []
                    if "Licensed to the Apache Software Foundation" in content:
                        hints.append("Apache-2.0 source header present")
                    for line_number, line in enumerate(content.splitlines(), 1):
                        if re.search(r"code from|copy from|源码来自|based on code|来源于", line, re.I):
                            hints.append({"line": line_number, "text": line.strip()})
                    if hints:
                        provenance.append({"path": relative, "sha256": sha(path), "hints": hints,
                                           "status": "Source declaration observed; exact provenance and required notices need review before porting."})
                collection.append(row)
        for path in sorted((module_path / "src").rglob("*")):
            if path.is_file() and path.suffix != ".java":
                resources.append({"module": module, "path": path.relative_to(upstream).as_posix(),
                                  "size_bytes": path.stat().st_size, "sha256": sha(path),
                                  "license_verification": "Unverified asset; root MIT is not evidence of third-party font/data rights."})
        module_files = [r for r in files if r["module"] == module]
        module_rows.append({"module": module, "main_java_files": len(module_files),
                            "test_java_files": sum(r["module"] == module for r in tests),
                            "non_java_src_files": sum(r["module"] == module for r in resources),
                            "status": overrides.get("modules", {}).get(module, {}).get("status", "Pending"),
                            "notes": overrides.get("modules", {}).get(module, {}).get("notes", "Port and behavior validation pending."),
                            "file_status_counts": {status: sum(r["status"] == status for r in module_files) for status in ["Pending", "Partial", "Complete"]},
                            "direct_internal_dependencies": sorted({r["artifact_id"] for r in dependencies if r["module"] == module and r["internal"] and r["kind"] == "direct_dependency" and r["scope_effective"] != "test"})})

    unknown_overrides = set(overrides.get("files", {})) - {f["path"] for f in files}
    if unknown_overrides:
        raise SystemExit(f"Migration overrides refer to missing main Java files: {sorted(unknown_overrides)}")
    for row in files:
        if row["status"] not in {"Pending", "Partial", "Complete"}:
            raise SystemExit(f"Unknown migration status for {row['path']}: {row['status']}")
    envelope = {"schema_version": 1, "upstream_repository": "https://github.com/ofdrw/ofdrw",
                "upstream_commit": actual, "upstream_version": version,
                "status_semantics": {"Pending": "No complete class parity claim; may have a planned target.",
                                     "Partial": "Specific bounded behavior adapted; upstream API/behavior parity remains pending.",
                                     "Complete": "Reserved for reviewed API and behavior parity with recorded evidence; unused initially."}}
    def write(name, key, rows):
        (output / name).write_text(json.dumps({**envelope, key: rows}, indent=2, ensure_ascii=False) + "\n")
    write("modules.json", "modules", module_rows)
    write("java-main-files.json", "files", files)
    write("java-test-files.json", "files", tests)
    write("source-assets.json", "files", resources)
    write("pom-dependencies.json", "dependencies", dependencies)
    write("poms.json", "poms", poms)
    write("build-plugins.json", "plugins", plugins)
    write("source-provenance.json", "files", provenance)
    with (output / "java-main-files.csv").open("w", newline="") as out:
        writer = csv.DictWriter(out, fieldnames=["module", "path", "qualified_file_type", "sha256", "status", "target", "notes"], extrasaction="ignore", lineterminator="\n")
        writer.writeheader()
        writer.writerows(files)
    totals = {"modules": len(modules), "main_java_files": len(files), "test_java_files": len(tests),
              "non_java_src_files": len(resources), "pom_files": len(poms),
              "dependency_declarations": len(dependencies), "build_plugin_declarations": len(plugins),
              "profile_declarations": sum(len(p["profiles"]) for p in poms),
              "main_file_status_counts": {s: sum(f["status"] == s for f in files) for s in ["Pending", "Partial", "Complete"]},
              "external_direct_coordinates": sorted({f'{r["group_id"]}:{r["artifact_id"]}:{r["version_effective"]}' for r in dependencies if r["kind"] == "direct_dependency" and not r["internal"]})}
    write("summary.json", "counts", totals)
    print(json.dumps(totals, indent=2))


if __name__ == "__main__":
    main()
