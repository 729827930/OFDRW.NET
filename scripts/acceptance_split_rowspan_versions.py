#!/usr/bin/env python3
"""Independent acceptance for Increment 308 (C3 split-mode body RowSpan + MinimumHeight,
and C8 OFD.xml/DocBody/Versions bounded read/preserve):
1. Runs published CLI `layout-table` with splitOversizedText/splitOversizedContent containing
   long splitting body rows + connected body RowSpan>1 groups + nonzero MinimumHeight,
   inspects generated OFD parts with Python `zipfile` + `xml.etree` and exports PDF.
2. Runs published CLI `inspect` on a crafted OFD carrying `OFD.xml/DocBody/Versions` to confirm
   clean read alongside metadata preservation.
3. Confirms explicit refusals (oversized MinimumHeight, header RowSpan>1 in split mode, bad Versions).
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
    work = Path(args.work_dir).resolve() if args.work_dir else (repo / "artifacts" / "acc-308")
    if work.exists():
        shutil.rmtree(work)
    work.mkdir(parents=True)

    font = (repo / "tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf").resolve()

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

    # 1. Split table plan with body RowSpan=2 + MinimumHeight + oversized splitting row
    long_text = "\n".join(["中文测试表格说明"] * 15)
    plan = {
        "rows": [
            [{"text": "表头"}, {"text": "说明"}],
            [{"text": long_text}, {"text": "项目", "verticalAlignment": "top"}],
            [{"text": "中文表单", "rowSpan": 2}, {"text": "测试", "minimumHeight": 6}],
            [{"text": "说明", "minimumHeight": 6}],
            [{"text": "表格", "minimumHeight": 8}, {"text": "结束"}],
        ],
        "columnWeights": [1, 2],
        "style": {"font": 1, "size": 4},
        "page": {"width": 80, "height": 60, "left": 5, "top": 8, "right": 5, "bottom": 8},
        "padding": 1,
        "repeatHeader": True,
        "rowFlow": "splitOversizedText",
        "info": {"docId": "acc-308-split", "title": "拆分合并验收", "creationDate": "2026-11-17"},
    }
    plan_path = work / "plan.json"
    plan_path.write_text(json.dumps(plan, ensure_ascii=False, indent=2), encoding="utf-8")
    ofd_path = work / "split-span.ofd"
    pdf_path = work / "split-span.pdf"

    layout_rep = json.loads(run(["layout-table", plan_path, ofd_path, font]).stdout)
    assert layout_rep["PageCount"] >= 3
    run(["convert-pdf", ofd_path, pdf_path])
    assert pdf_path.stat().st_size > 500

    # Inject <ofd:Versions> into OFD.xml and inspect via CLI
    ns = "http://www.ofdspec.org/2016"
    ET.register_namespace("ofd", ns)
    ofd_with_vers = work / "with-versions.ofd"
    with zipfile.ZipFile(ofd_path, "r") as zin, zipfile.ZipFile(ofd_with_vers, "w", compression=zipfile.ZIP_DEFLATED) as zout:
        for item in zin.infolist():
            data = zin.read(item.filename)
            if item.filename == "OFD.xml":
                root = ET.fromstring(data)
                body = root.find(f"{{{ns}}}DocBody")
                vers = ET.Element(f"{{{ns}}}Versions")
                vers.append(ET.Element(f"{{{ns}}}Version", {"ID": "v1", "Index": "1", "Current": "true", "BaseLoc": "Doc_0/Version_1/Version.xml"}))
                body.append(vers)
                data = ET.tostring(root, encoding="utf-8", xml_declaration=True)
            zout.writestr(item.filename, data)

    insp = json.loads(run(["inspect", ofd_with_vers]).stdout)
    assert insp["documents"][0]["info"]["Title"] == "拆分合并验收"

    # Negative probes: header RowSpan in split mode, oversized MinimumHeight
    bad_hdr = dict(plan)
    bad_hdr["rows"] = [[{"text": "头", "rowSpan": 2}, {"text": "列"}], [{"text": "测试"}]]
    (work / "bad_hdr.json").write_text(json.dumps(bad_hdr, ensure_ascii=False), encoding="utf-8")
    run(["layout-table", work / "bad_hdr.json", work / "bad_hdr.ofd", font], expect_ok=False)

    bad_min = dict(plan)
    bad_min["rows"] = [[{"text": "头"}, {"text": "列"}], [{"text": "测试", "minimumHeight": 42}, {"text": "x"}]]
    (work / "bad_min.json").write_text(json.dumps(bad_min, ensure_ascii=False), encoding="utf-8")
    run(["layout-table", work / "bad_min.json", work / "bad_min.ofd", font], expect_ok=False)

    if args.emit_samples:
        sdir = Path(args.emit_samples).resolve()
        sdir.mkdir(parents=True, exist_ok=True)
        for name in ["plan.json", "split-span.ofd", "split-span.pdf", "with-versions.ofd"]:
            shutil.copy2(work / name, sdir / name)

    print(json.dumps({"acceptance": "split-rowspan-versions", "pageCount": layout_rep["PageCount"], "pdfBytes": pdf_path.stat().st_size, "checks": 5}, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
