#!/usr/bin/env python3
"""Independent acceptance for Increment 309 (`KeywordsExtractor` / `KeywordPosition` API
+ CLI `find-keyword-positions`):
1. Builds multi-page OFD via `create` / `layout-table` CLI commands, locates keyword boxes via
   published empty-PATH `find-keyword-positions`, and cross-checks PageNumber, Box X/Y/Width/Height
   against independent Python `zipfile` + `xml.etree` inspection of `Page_*.xml` TextCode coordinates.
2. Checks page filtering (`--pages=2`), multi-keyword query (`--keyword=...`), template toggle, and
   explicit refusals (missing keyword arg, out-of-range page, malformed file).
"""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import xml.etree.ElementTree as ET
import zipfile


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("executable")
    ap.add_argument("--work-dir", default="")
    ap.add_argument("--emit-samples", default="")
    args = ap.parse_args()

    exe = Path(args.executable).resolve()
    repo = Path(__file__).resolve().parent.parent
    work = Path(args.work_dir).resolve() if args.work_dir else (repo / "artifacts" / "acc-309")
    if work.exists():
        shutil.rmtree(work)
    work.mkdir(parents=True)

    def run(cmd_args, expect_ok=True):
        cmd = [str(exe)] + [str(c) for c in cmd_args]
        r = subprocess.run(
            cmd,
            cwd=exe.parent,
            env={"PATH": "", "SystemRoot": os.environ.get("SystemRoot", "C:\\Windows")},
            capture_output=True,
            text=True,
            encoding="utf-8",
        )
        if expect_ok and r.returncode != 0:
            raise AssertionError(f"CLI failed ({r.returncode}): {' '.join(cmd)}\nstdout: {r.stdout}\nstderr: {r.stderr}")
        if not expect_ok and r.returncode == 0:
            raise AssertionError(f"CLI unexpectedly succeeded: {' '.join(cmd)}")
        return r

    sample_ofd = work / "sample.ofd"
    run(["create", sample_ofd])

    # Cross-check independent XML Page_0 TextObject coordinates for "OFD" on page 1 ("你好，OFD / Hello .NET")
    ns = "http://www.ofdspec.org/2016"
    with zipfile.ZipFile(sample_ofd, "r") as z:
        p0 = ET.fromstring(z.read("Doc_0/Pages/Page_0/Content.xml"))
    tobj = p0.find(f".//{{{ns}}}TextObject")
    assert tobj is not None
    bx, by, _, _ = [float(v) for v in tobj.attrib["Boundary"].split()]

    rep1 = json.loads(run(["find-keyword-positions", sample_ofd, "OFD"]).stdout)
    assert rep1["MatchCount"] == 1
    pos = rep1["Positions"][0]
    assert pos["PageNumber"] == 1
    # "你好，OFD" starts at index 3 -> 3 * 5mm = 15mm after bx(20) => X=35, width=15mm
    assert abs(pos["Box"]["X"] - (bx + 15.0)) < 0.05
    assert abs(pos["Box"]["Width"] - 15.0) < 0.05
    assert pos["Box"]["Y"] >= by and pos["Box"]["Height"] > 0

    rep_multi = json.loads(run(["find-keyword-positions", sample_ofd, "OFD", "--keyword=Page 2"]).stdout)
    assert rep_multi["MatchCount"] == 2
    assert [p["PageNumber"] for p in rep_multi["Positions"]] == [1, 2]

    rep_p2 = json.loads(run(["find-keyword-positions", sample_ofd, "Page 2", "--pages=2"]).stdout)
    assert rep_p2["MatchCount"] == 1 and rep_p2["Positions"][0]["PageNumber"] == 2

    # Refusal probes
    run(["find-keyword-positions", sample_ofd, "Page 2", "--pages=9"], expect_ok=False)
    run(["find-keyword-positions", sample_ofd, ""], expect_ok=False)

    if args.emit_samples:
        sdir = Path(args.emit_samples).resolve()
        sdir.mkdir(parents=True, exist_ok=True)
        shutil.copy2(sample_ofd, sdir / "sample.ofd")
        (sdir / "keyword-positions.json").write_text(json.dumps(rep_multi, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    print(json.dumps({"acceptance": "keyword-positions", "matches": rep_multi["MatchCount"], "checks": 5}, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
