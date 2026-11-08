#!/usr/bin/env python3
"""Local-only font-subset read-only report acceptance: independent XML/scalar counting, FontTools
glyph-count verification for embedded fonts, published `inspect-font-subset` outcome comparison and
an explicit missing-font refusal. No font writing, subsetting, network or deployment."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import xml.etree.ElementTree as ET
import zipfile
import posixpath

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
clean = work / "clean"
clean.mkdir()
empty = work / "empty-path"
empty.mkdir()
samples = root / "samples" / "documents" / "font-subset-report"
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
broken = samples / "broken-font.ofd"
committed_report = samples / "report.json"
extended = samples / "extended.ofd"
extended_report = samples / "extended-report.json"
for required in (source, broken, committed_report, extended, extended_report):
    if not required.is_file():
        raise AssertionError(f"Missing tracked sample {required}")

try:
    # 1) Independent ZIP/XML and scalar counting for page + first-level templates.
    with zipfile.ZipFile(source) as archive:
        if archive.testzip() is not None:
            raise AssertionError("Source OFD ZIP CRC failure")
        ofd = ET.fromstring(archive.read("OFD.xml"))
        body = ofd.find("o:DocBody", NS)
        document_part = body.find("o:DocRoot", NS).text.strip()
        document = ET.fromstring(archive.read(document_part))
        pages = list(document.find("o:Pages", NS))
        template_elements = []
        common = document.find("o:CommonData", NS)
        if common is not None:
            template_elements = common.findall("o:TemplatePage", NS)
        document_dir = posixpath.dirname(document_part)
        sources = [posixpath.normpath(posixpath.join(document_dir, page.get("BaseLoc"))) for page in pages]
        sources.extend(posixpath.normpath(posixpath.join(document_dir, template.get("BaseLoc"))) for template in template_elements)
        text_objects = 0
        scalars = 0
        fonts = set()
        for part in sources:
            page = ET.fromstring(archive.read(part))
            for text in page.iter("{http://www.ofdspec.org/2016}TextObject"):
                text_objects += 1
                fonts.add(text.get("Font"))
                for code in text.findall("o:TextCode", NS):
                    scalars += len((code.text or "").encode("utf-16-le")) // 2
        font_parts = []
        for name in archive.namelist():
            if name.lower().endswith((".ttf", ".otf", ".ttc", ".otc")):
                font_parts.append(name)
        if len(font_parts) < 2:
            raise AssertionError(f"Expected at least two embedded font parts, got {font_parts}")
        from fontTools.ttLib import TTFont
        font_glyphs = {}
        for name in font_parts:
            data = archive.read(name)
            font = TTFont(__import__("io").BytesIO(data), lazy=True)
            font_glyphs[name] = font["maxp"].numGlyphs
            font.close()
    committed = json.loads(committed_report.read_text(encoding="utf-8"))
    if committed["PageCount"] != len(pages):
        raise AssertionError("Committed report page count mismatch")
    if committed["TemplateCount"] != len(template_elements):
        raise AssertionError("Committed report template count mismatch")
    if committed["TextObjectCount"] != text_objects:
        raise AssertionError(f"Committed TextObjectCount {committed['TextObjectCount']} != {text_objects}")
    if committed["UnicodeScalars"] != scalars:
        raise AssertionError(f"Committed UnicodeScalars {committed['UnicodeScalars']} != {scalars}")
    if committed["ReadOnly"] is not True or committed["SubsetWritingSupported"] is not False:
        raise AssertionError("Committed report must be read-only and not claim subset writing")
    if committed["FontCount"] != 2:
        raise AssertionError("Committed report font count mismatch")
    verified = {}
    for usage in committed["Fonts"]:
        base = usage["FontDataPath"].split("/")[-1]
        matches = [name for name in font_glyphs if name.endswith(base)]
        if len(matches) != 1:
            raise AssertionError(f"Cannot match report font path {usage['FontDataPath']}")
        if usage["GlyphCount"] != font_glyphs[matches[0]]:
            raise AssertionError(f"GlyphCount mismatch for {base}")
        if usage["UsedGlyphCount"] <= 0 or usage["UsedGlyphCount"] > usage["GlyphCount"]:
            raise AssertionError(f"Invalid used glyph count for {base}")
        verified[base] = {"glyphCount": usage["GlyphCount"], "usedGlyphCount": usage["UsedGlyphCount"]}
    report["independent"] = {"textObjects": text_objects, "scalars": scalars, "fontParts": font_glyphs,
                             "verified": verified}

    # 2) Published CLI matches the committed report and exposes counts only.
    inspected = run([executable, "inspect-font-subset", source])
    live = json.loads(inspected.stdout)
    for field in ("PageCount", "TemplateCount", "TextObjectCount", "UnicodeScalars", "FontCount"):
        if live.get(field) != committed.get(field):
            raise AssertionError(f"CLI {field} differs from committed report")
    if live.get("ReadOnly") is not True or live.get("SubsetWritingSupported") is not False:
        raise AssertionError("CLI report does not stay read-only/non-writing")
    if [font.get("GlyphCount") for font in live.get("Fonts") or []] != [font.get("GlyphCount") for font in committed["Fonts"]]:
        raise AssertionError("CLI glyph counts differ from committed report")
    for secret in ("中文表单", "表单", "AV"):
        if secret in inspected.stdout:
            raise AssertionError(f"Font subset report exposed text content {secret!r}")
    report["cli"] = {"textObjects": live["TextObjectCount"], "fonts": live["FontCount"],
                     "glyphCounts": [font.get("GlyphCount") for font in live.get("Fonts") or []]}

    # 3) Extended scope: composite-expanded and annotation-appearance text.
    extended_texts = 0
    extended_scalars = 0
    with zipfile.ZipFile(extended) as archive:
        if archive.testzip() is not None:
            raise AssertionError("Extended OFD ZIP CRC failure")
        for name in archive.namelist():
            if not name.endswith(".xml") or name == "OFD.xml":
                continue
            try:
                xml = ET.fromstring(archive.read(name))
            except ET.ParseError:
                raise AssertionError(f"Extended XML part is malformed: {name}")
            for text in xml.iter("{http://www.ofdspec.org/2016}TextObject"):
                extended_texts += 1
                for code in text.findall("o:TextCode", NS):
                    extended_scalars += len((code.text or "").encode("utf-16-le")) // 2
    committed_extended = json.loads(extended_report.read_text(encoding="utf-8"))
    if committed_extended["TextObjectCount"] != extended_texts or committed_extended["UnicodeScalars"] != extended_scalars:
        raise AssertionError("Extended report totals disagree with all-part XML counting")
    for field in ("PageTextObjects", "TemplateTextObjects", "CompositeTextObjects", "AnnotationTextObjects"):
        if committed_extended.get(field) != 1:
            raise AssertionError(f"Extended report category {field} is not 1")
    if committed_extended.get("CompositeInstanceCount") != 1 or committed_extended.get("AnnotationInstanceCount") != 1:
        raise AssertionError("Extended report instance categories are not 1")
    inspected_extended = run([executable, "inspect-font-subset", extended])
    live_extended = json.loads(inspected_extended.stdout)
    for field in ("TextObjectCount", "UnicodeScalars", "PageTextObjects", "TemplateTextObjects", "CompositeTextObjects", "AnnotationTextObjects"):
        if live_extended.get(field) != committed_extended.get(field):
            raise AssertionError(f"Extended CLI {field} differs from committed report")
    for secret in ("表单", "中文"):
        if secret in inspected_extended.stdout:
            raise AssertionError(f"Extended report exposed text content {secret!r}")
    report["extended"] = {"textObjects": extended_texts, "scalars": extended_scalars,
                          "categories": {field: committed_extended[field] for field in
                                         ("PageTextObjects", "TemplateTextObjects", "CompositeTextObjects", "AnnotationTextObjects")}}

    # 4) Undeclared font reference must refuse explicitly.
    broken_run = subprocess.run([str(executable), "inspect-font-subset", str(broken)], cwd=clean, env=app_env,
                                capture_output=True, text=True, encoding="utf-8")
    if broken_run.returncode == 0:
        raise AssertionError("Undeclared font reference was accepted")
    report["checks"].append({"command": ["inspect-font-subset broken-font refusal"],
                             "exitCode": broken_run.returncode, "expectedExitCode": "nonzero", "passed": True})
    report["refusal"] = {"exit": broken_run.returncode}

    report["independentTools"] = {"python": sys.version.split()[0], "fonttools": __import__("fontTools").version}
    report["passed"] = True
except Exception as error:  # noqa: BLE001 - acceptance report
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "font-subset-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Font subset acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'font-subset-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)
