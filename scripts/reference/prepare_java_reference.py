#!/usr/bin/env python3
"""Prepare an isolated test-only pinned Java reader. Never a product runtime requirement.
Downloads only hash-pinned public Maven artifacts already audited in the stored manifest.
"""
import argparse
import hashlib
import io
import json
import os
from pathlib import Path
import subprocess
import tarfile
import urllib.request

PIN = "cfff87a210109080fbdf2bdf4025da5c3a70d3a3"
MODULES = ["ofdrw-gv", "ofdrw-core", "ofdrw-gm", "ofdrw-pkg", "ofdrw-reader"]
parser = argparse.ArgumentParser()
parser.add_argument("--upstream", required=True, type=Path)
parser.add_argument("--work-dir", required=True, type=Path, help="Must not already exist")
parser.add_argument("--java", default="java", help="JDK with jdk.compiler module")
args = parser.parse_args()
root = Path(__file__).resolve().parents[2]
env = dict(os.environ, GIT_CONFIG_GLOBAL=os.devnull, GIT_CONFIG_NOSYSTEM="1")
head = subprocess.check_output(["git", "-C", str(args.upstream), "rev-parse", "HEAD"], env=env, text=True).strip()
if head != PIN:
    raise ValueError("Reference checkout does not match the exact pinned commit")
work = args.work_dir.resolve()
work.mkdir(parents=True, exist_ok=False)
source = work / "source"
source.mkdir()
archive = subprocess.check_output(["git", "-C", str(args.upstream), "archive", PIN, "LICENSE", *[m + "/src/main/java" for m in MODULES]], env=env)
with tarfile.open(fileobj=io.BytesIO(archive)) as tar:
    tar.extractall(source, filter="data")
lib = work / "lib"
lib.mkdir()
manifest = json.loads((root / "docs/verification/increment-03-java-dependencies.json").read_text())
for artifact in manifest:
    url = artifact["url"]
    if not url.startswith("https://repo.maven.apache.org/maven2/"):
        raise ValueError("Unapproved reference artifact URL")
    data = urllib.request.urlopen(url, timeout=60).read()
    if hashlib.sha256(data).hexdigest() != artifact["sha256"]:
        raise ValueError("Reference artifact hash mismatch: " + artifact["coordinate"])
    (lib / url.rsplit("/", 1)[-1]).write_bytes(data)
classes = work / "classes"
classes.mkdir()
sources = sorted(source.rglob("*.java"))
sources.extend([root / "scripts/reference/ReferenceRead.java", root / "scripts/reference/DateProbe.java"])
(work / "sources.args").write_text("\n".join('"' + str(p) + '"' for p in sources) + "\n")
classpath = os.pathsep.join(str(p) for p in sorted(lib.glob("*.jar")))
command = [args.java, "-Duser.home=" + str(work / "home"), "-m", "jdk.compiler/com.sun.tools.javac.Main", "-encoding", "UTF-8", "-source", "8", "-target", "8", "-cp", classpath, "-d", str(classes), "@" + str(work / "sources.args")]
with (work / "build.log").open("w") as output:
    result = subprocess.run(command, stdout=output, stderr=output)
if result.returncode:
    raise RuntimeError("Reference compilation failed; inspect " + str(work / "build.log"))
(work / "classpath.txt").write_text(str(classes) + os.pathsep + classpath + "\n")
print(f"Prepared {len(sources)-2} pinned Java source files. Test harness classpath: {work / 'classpath.txt'}")
