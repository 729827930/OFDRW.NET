#!/usr/bin/env python3
"""Independent acceptance for writing TrueType subsets back into an OFD package:
ZIP part byte comparison, FontTools validation, published-CLI text/render/PDF equivalence,
and explicit no-overwrite/refusal behavior. No network, deployment or document mutation."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import struct
import sys
import zipfile
import xml.etree.ElementTree as ET

parser = argparse.ArgumentParser()
parser.add_argument("--published", required=True)
parser.add_argument("--work-dir", required=True)
parser.add_argument("--dotnet-root", required=True)
args = parser.parse_args()
root = Path(__file__).resolve().parent.parent
published = Path(args.published).resolve()
work = Path(args.work_dir).resolve()
if work.exists():
    parser.error("--work-dir must not already exist")
work.mkdir(parents=True)
clean, empty = work / "clean", work / "empty-path"
clean.mkdir(); empty.mkdir()
samples = root / "samples" / "documents" / "font-subset-package"
original, subset, report_path = samples / "original.ofd", samples / "subset.ofd", samples / "report.json"
report = {"platform": sys.platform, "checks": []}


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def run(command, expected=0, cwd=clean):
    result = subprocess.run([str(x) for x in command], cwd=cwd, env=app_env, capture_output=True, text=True, encoding="utf-8")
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
try:
    from fontTools.ttLib import TTFont
    from PIL import Image
    for required in (original, subset, report_path):
        if not required.is_file():
            raise AssertionError(f"Missing tracked sample {required}")
    original_hash = sha(original)
    with zipfile.ZipFile(original) as a, zipfile.ZipFile(subset) as b:
        if a.testzip() is not None or b.testzip() is not None:
            raise AssertionError("OFD ZIP CRC failure")
        names_a, names_b = set(a.namelist()), set(b.namelist())
        if names_a != names_b:
            raise AssertionError("Package part names changed")
        changed = [name for name in names_a if a.read(name) != b.read(name)]
        font_parts = [name for name in changed if name.lower().endswith((".ttf", ".otf", ".ttc", ".otc"))]
        if font_parts != [name for name in changed if name.lower().endswith((".ttf", ".otf"))]:
            raise AssertionError("Non-font part changed")
        if len(font_parts) != 1:
            raise AssertionError(f"Expected exactly one changed font part, got {changed}")
        font_part = font_parts[0]
        original_font, subset_font = a.read(font_part), b.read(font_part)
        if len(subset_font) >= len(original_font):
            raise AssertionError("Subset font part is not smaller")
    committed = json.loads(report_path.read_text(encoding="utf-8"))
    if committed["ReplacedFonts"] != 1 or committed["Parts"][0]["PartPath"].replace("\\", "/") != font_part.replace("\\", "/"):
        raise AssertionError("Report font part identity differs")
    if committed["OriginalFontBytes"] != len(original_font) or committed["SubsetFontBytes"] != len(subset_font):
        raise AssertionError("Report byte counts differ")
    before = TTFont(__import__("io").BytesIO(original_font), lazy=False)
    after = TTFont(__import__("io").BytesIO(subset_font), lazy=False)
    if before.getGlyphOrder() != after.getGlyphOrder():
        raise AssertionError("Glyph order changed")
    if dict(before.getBestCmap()) != dict(after.getBestCmap()):
        raise AssertionError("Cmap changed")
    if list(before["hmtx"].metrics.items()) != list(after["hmtx"].metrics.items()):
        raise AssertionError("Hmtx changed")
    empty_glyphs = [i for i, name in enumerate(after.getGlyphOrder()) if after["glyf"][name].numberOfContours == 0]
    if not empty_glyphs or len(empty_glyphs) >= len(after.getGlyphOrder()):
        raise AssertionError("Subset did not empty unused glyphs")
    report["font"] = {"part": font_part, "originalBytes": len(original_font), "subsetBytes": len(subset_font),
                      "glyphCount": after["maxp"].numGlyphs, "emptyGlyphs": empty_glyphs}
    before.close(); after.close()

    text_original = run([executable, "export-text", original, clean / "original.txt"])
    text_subset = run([executable, "export-text", subset, clean / "subset.txt"])
    if (clean / "original.txt").read_bytes() != (clean / "subset.txt").read_bytes():
        raise AssertionError("Exported text changed")
    run([executable, "render", original, 1, 240, 160, clean / "original.png"])
    run([executable, "render", subset, 1, 240, 160, clean / "subset.png"])
    a_img, b_img = Image.open(clean / "original.png"), Image.open(clean / "subset.png")
    if a_img.size != b_img.size or a_img.tobytes() != b_img.tobytes():
        raise AssertionError("Rendered page pixels changed")
    report["pixels"] = {"size": list(a_img.size), "equal": True}
    run([executable, "convert-pdf", original, clean / "original.pdf"])
    run([executable, "convert-pdf", subset, clean / "subset.pdf"])
    for pdf in (clean / "original.pdf", clean / "subset.pdf"):
        data = pdf.read_bytes()
        if not data.startswith(b"%PDF") or b"/Type /Pages" not in data:
            raise AssertionError(f"Invalid PDF {pdf}")
    # Pruned-cmap variant: only the same font part changes, used A/V mappings remain, B mapping is removed.
    pruned_path = samples / "subset-pruned.ofd"
    with zipfile.ZipFile(pruned_path) as pr, zipfile.ZipFile(original) as og:
        if pr.testzip() is not None:
            raise AssertionError("Pruned OFD ZIP CRC failure")
        if set(pr.namelist()) != set(og.namelist()):
            raise AssertionError("Pruned package part names changed")
        pruned_changed = [n for n in pr.namelist() if pr.read(n) != og.read(n)]
        if pruned_changed != [font_part]:
            raise AssertionError(f"Pruned package changed unexpected parts: {pruned_changed}")
        pruned_font = pr.read(font_part)
    if len(pruned_font) >= len(subset_font):
        raise AssertionError("Pruned font is not smaller than the non-pruned subset")
    pruned_before = TTFont(__import__("io").BytesIO(original_font), lazy=False)
    pruned_after = TTFont(__import__("io").BytesIO(pruned_font), lazy=False)
    if pruned_before.getGlyphOrder() != pruned_after.getGlyphOrder():
        raise AssertionError("Pruned glyph order changed")
    before_cmap, after_cmap = pruned_before.getBestCmap(), pruned_after.getBestCmap()
    for ch in "AV":
        if before_cmap.get(ord(ch)) != after_cmap.get(ord(ch)):
            raise AssertionError(f"Pruned used mapping changed: {ch}")
    if len(after_cmap) >= len(before_cmap):
        raise AssertionError("Pruned cmap did not remove unused mappings")
    pruned_before.close(); pruned_after.close()
    run([executable, "export-text", pruned_path, clean / "pruned.txt"])
    if (clean / "pruned.txt").read_bytes() != (clean / "original.txt").read_bytes():
        raise AssertionError("Pruned exported text changed")
    run([executable, "render", pruned_path, 1, 240, 160, clean / "pruned.png"])
    with Image.open(clean / "pruned.png") as pruned_img:
        if pruned_img.tobytes() != a_img.tobytes():
            raise AssertionError("Pruned rendered pixels changed")
    pruned_generated = clean / "pruned-generated.ofd"
    run([executable, "subset-fonts", original, pruned_generated, "--prune-cmap"])
    with zipfile.ZipFile(pruned_generated) as pg, zipfile.ZipFile(pruned_path) as ps:
        if pg.testzip() is not None:
            raise AssertionError("Pruned CLI OFD ZIP CRC failure")
        if any(pg.read(n) != ps.read(n) for n in pg.namelist()):
            raise AssertionError("CLI --prune-cmap output differs from committed pruned sample")
    report["pruned"] = {"fontBytes": len(pruned_font), "cmapEntries": [len(before_cmap), len(after_cmap)]}

    # Compact-glyph variant: retained glyphs renumbered, numGlyphs shrinks, used text/pixels stay equal.
    compact_path = samples / "subset-compact.ofd"
    with zipfile.ZipFile(compact_path) as cp, zipfile.ZipFile(original) as og2:
        if cp.testzip() is not None:
            raise AssertionError("Compact OFD ZIP CRC failure")
        compact_changed = [n for n in cp.namelist() if cp.read(n) != og2.read(n)]
        if compact_changed != [font_part]:
            raise AssertionError(f"Compact package changed unexpected parts: {compact_changed}")
        compact_font = cp.read(font_part)
    if len(compact_font) >= len(pruned_font):
        raise AssertionError("Renumbered font is not smaller than the pruned subset")
    compact_after = TTFont(__import__("io").BytesIO(compact_font), lazy=False)
    if compact_after["maxp"].numGlyphs != 3:
        raise AssertionError("Renumbered font glyph count is not 3")
    compact_cmap = compact_after.getBestCmap()
    if compact_after.getGlyphID(compact_cmap[ord("A")]) != 1 or compact_after.getGlyphID(compact_cmap[ord("V")]) != 2:
        raise AssertionError("Renumbered cmap does not map A/V to compact IDs")
    compact_after.close()
    run([executable, "export-text", compact_path, clean / "compact.txt"])
    if (clean / "compact.txt").read_bytes() != (clean / "original.txt").read_bytes():
        raise AssertionError("Compact exported text changed")
    run([executable, "render", compact_path, 1, 240, 160, clean / "compact.png"])
    with Image.open(clean / "compact.png") as compact_img:
        if compact_img.tobytes() != a_img.tobytes():
            raise AssertionError("Compact rendered pixels changed")
    compact_generated = clean / "compact-generated.ofd"
    run([executable, "subset-fonts", original, compact_generated, "--compact-glyphs"])
    with zipfile.ZipFile(compact_generated) as cg, zipfile.ZipFile(compact_path) as cs:
        if cg.testzip() is not None or any(cg.read(n) != cs.read(n) for n in cg.namelist()):
            raise AssertionError("CLI --compact-glyphs output differs from committed compact sample")
    report["compact"] = {"fontBytes": len(compact_font), "glyphCount": 3}

    # Composite glyph package: closure keeps base glyph, compact IDs and component reference rewritten.
    comp_original = samples / "original-composite.ofd"
    comp_subset = samples / "subset-composite.ofd"
    with zipfile.ZipFile(comp_original) as co, zipfile.ZipFile(comp_subset) as cs2:
        if co.testzip() is not None or cs2.testzip() is not None:
            raise AssertionError("Composite ZIP CRC failure")
        comp_changed = [n for n in co.namelist() if co.read(n) != cs2.read(n)]
        comp_font_parts = [n for n in comp_changed if n.lower().endswith(".ttf")]
        if len(comp_font_parts) != 1 or len(comp_changed) != 1:
            raise AssertionError("Composite package changed unexpected parts")
        comp_font = cs2.read(comp_font_parts[0])
    comp_after = TTFont(__import__("io").BytesIO(comp_font), lazy=False)
    if comp_after["maxp"].numGlyphs != 3:
        raise AssertionError("Composite compact glyph count is not 3")
    comp_cmap = comp_after.getBestCmap()
    composite_name = comp_cmap[ord("B")]
    base_name = comp_cmap[ord("A")]
    components = comp_after["glyf"][composite_name].components
    if len(components) != 1 or components[0].glyphName != base_name:
        raise AssertionError("Composite component reference was not rewritten to the compact base glyph")
    comp_after.close()
    run([executable, "export-text", comp_original, clean / "composite-original.txt"])
    run([executable, "export-text", comp_subset, clean / "composite.txt"])
    if (clean / "composite.txt").read_bytes() != (clean / "composite-original.txt").read_bytes():
        raise AssertionError("Composite exported text changed")
    run([executable, "render", comp_original, 1, 240, 160, clean / "composite-original.png"])
    run([executable, "render", comp_subset, 1, 240, 160, clean / "composite.png"])
    with Image.open(clean / "composite-original.png") as comp_original_img, Image.open(clean / "composite.png") as comp_img:
        if comp_original_img.tobytes() != comp_img.tobytes():
            raise AssertionError("Composite rendered pixels changed")
    comp_generated = clean / "composite-generated.ofd"
    run([executable, "subset-fonts", comp_original, comp_generated, "--compact-glyphs"])
    with zipfile.ZipFile(comp_generated) as cg2, zipfile.ZipFile(comp_subset) as cs3:
        if cg2.testzip() is not None or any(cg2.read(n) != cs3.read(n) for n in cg2.namelist()):
            raise AssertionError("CLI compact composite output differs from committed sample")
    report["composite"] = {"fontBytes": len(comp_font), "glyphCount": 3, "component": base_name}

    # Collection face variant: payload starts as TTC, package rewrite replaces it with a standalone subset sfnt.
    coll_original = samples / "original-collection.ofd"
    coll_subset = samples / "subset-collection.ofd"
    with zipfile.ZipFile(coll_original) as co2, zipfile.ZipFile(coll_subset) as cs4:
        if co2.testzip() is not None or cs4.testzip() is not None:
            raise AssertionError("Collection ZIP CRC failure")
        coll_changed = [n for n in co2.namelist() if co2.read(n) != cs4.read(n)]
        coll_font_parts = [n for n in coll_changed if n.lower().endswith((".ttf", ".otf", ".ttc"))]
        if len(coll_font_parts) != 1 or len(coll_changed) != 1:
            raise AssertionError("Collection package changed unexpected parts")
        coll_original_font = co2.read(coll_font_parts[0])
        coll_font = cs4.read(coll_font_parts[0])
    if struct.unpack(">I", coll_original_font[:4])[0] != 0x74746366:
        raise AssertionError("Committed collection source is not a TTC payload")
    if struct.unpack(">I", coll_font[:4])[0] not in (0x00010000, 0x74727565):
        raise AssertionError("Collection subset payload is not a standalone TrueType sfnt")
    coll_after = TTFont(__import__("io").BytesIO(coll_font), lazy=False)
    if coll_after["maxp"].numGlyphs != 3:
        raise AssertionError("Collection subset glyph count is not 3")
    coll_after.close()
    run([executable, "export-text", coll_original, clean / "collection-original.txt"])
    run([executable, "export-text", coll_subset, clean / "collection.txt"])
    if (clean / "collection.txt").read_bytes() != (clean / "collection-original.txt").read_bytes():
        raise AssertionError("Collection exported text changed")
    run([executable, "render", coll_original, 1, 240, 160, clean / "collection-original.png"])
    run([executable, "render", coll_subset, 1, 240, 160, clean / "collection.png"])
    with Image.open(clean / "collection-original.png") as coi, Image.open(clean / "collection.png") as ci:
        if coi.tobytes() != ci.tobytes():
            raise AssertionError("Collection rendered pixels changed")
    coll_generated = clean / "collection-generated.ofd"
    run([executable, "subset-fonts", coll_original, coll_generated, "--compact-glyphs"])
    with zipfile.ZipFile(coll_generated) as cg3, zipfile.ZipFile(coll_subset) as cs5:
        if cg3.testzip() is not None or any(cg3.read(n) != cs5.read(n) for n in cg3.namelist()):
            raise AssertionError("CLI collection compact output differs from committed sample")
    report["collection"] = {"originalBytes": len(coll_original_font), "subsetBytes": len(coll_font), "glyphCount": 3}

    # Mixed document: unsupported CFF is skipped explicitly while the TrueType part is subset.
    mixed_original = samples / "original-mixed.ofd"
    mixed_subset = samples / "subset-mixed.ofd"
    with zipfile.ZipFile(mixed_original) as mo, zipfile.ZipFile(mixed_subset) as ms:
        if mo.testzip() is not None or ms.testzip() is not None:
            raise AssertionError("Mixed ZIP CRC failure")
        mixed_changed = [n for n in mo.namelist() if mo.read(n) != ms.read(n)]
        mixed_font_parts = [n for n in mixed_changed if n.lower().endswith((".ttf", ".otf", ".ttc"))]
        if len(mixed_font_parts) != 1 or len(mixed_changed) != 1:
            raise AssertionError("Mixed package changed unexpected parts")
        mixed_font = ms.read(mixed_font_parts[0])
        cff_parts = [n for n in mo.namelist() if n.lower().endswith((".otf", ".otc")) and n not in mixed_changed]
        if not cff_parts:
            raise AssertionError("Mixed package lost its skipped CFF font part")
    mixed_report = json.loads((samples / "report-mixed.json").read_text(encoding="utf-8"))
    if mixed_report["ReplacedFonts"] != 1 or mixed_report["SkippedFonts"] != 1:
        raise AssertionError("Mixed report replace/skip counts differ")
    if not any("CFF" in (part.get("SkipReason") or "") for part in mixed_report["Parts"]):
        raise AssertionError("Mixed report does not explain the skipped CFF font")
    run([executable, "export-text", mixed_original, clean / "mixed-original.txt"])
    run([executable, "export-text", mixed_subset, clean / "mixed.txt"])
    if (clean / "mixed.txt").read_bytes() != (clean / "mixed-original.txt").read_bytes():
        raise AssertionError("Mixed exported text changed")
    run([executable, "render", mixed_original, 1, 240, 160, clean / "mixed-original.png"])
    run([executable, "render", mixed_subset, 1, 240, 160, clean / "mixed.png"])
    with Image.open(clean / "mixed-original.png") as moi, Image.open(clean / "mixed.png") as mi:
        if moi.tobytes() != mi.tobytes():
            raise AssertionError("Mixed rendered pixels changed")
    mixed_generated = clean / "mixed-generated.ofd"
    run([executable, "subset-fonts", mixed_original, mixed_generated, "--prune-cmap", "--skip-unsupported-fonts"])
    with zipfile.ZipFile(mixed_generated) as mg, zipfile.ZipFile(mixed_subset) as ms2:
        if mg.testzip() is not None or any(mg.read(n) != ms2.read(n) for n in mg.namelist()):
            raise AssertionError("CLI mixed skip output differs from committed sample")
    report["mixed"] = {"changed": mixed_changed, "skipped": cff_parts}

    # CFF same-length cull: used charstrings stay identical, unused ones become endchar padding.
    cff_original = samples / "original-cff.ofd"
    cff_subset = samples / "subset-cff.ofd"
    with zipfile.ZipFile(cff_original) as cfo, zipfile.ZipFile(cff_subset) as cfs:
        if cfo.testzip() is not None or cfs.testzip() is not None:
            raise AssertionError("CFF ZIP CRC failure")
        cff_changed = [n for n in cfo.namelist() if cfo.read(n) != cfs.read(n)]
        cff_parts = [n for n in cff_changed if n.lower().endswith((".otf", ".ttf"))]
        if len(cff_parts) != 1 or len(cff_changed) != 1:
            raise AssertionError("CFF package changed unexpected parts")
        cff_original_font = cfo.read(cff_parts[0])
        cff_font = cfs.read(cff_parts[0])
    if len(cff_font) >= len(cff_original_font):
        raise AssertionError("CFF shortening did not reduce the font payload bytes")
    cff_before = TTFont(__import__("io").BytesIO(cff_original_font), lazy=False)
    cff_after = TTFont(__import__("io").BytesIO(cff_font), lazy=False)
    if cff_before.getGlyphOrder() != cff_after.getGlyphOrder():
        raise AssertionError("CFF glyph order changed")
    before_cs = cff_before["CFF "].cff[0].CharStrings
    after_cs = cff_after["CFF "].cff[0].CharStrings
    order = cff_before.getGlyphOrder()
    cmap = cff_before.getBestCmap()
    used_names = {cmap[ord("A")], cmap[ord("B")]}
    for glyph in used_names:
        if before_cs[glyph].bytecode != after_cs[glyph].bytecode:
            raise AssertionError(f"Used CFF charstring changed: {glyph}")
    changed_cs = [name for name in order if name not in used_names and before_cs[name].bytecode != after_cs[name].bytecode]
    if not changed_cs or not all(after_cs[name].bytecode.startswith(b"\x0e") for name in changed_cs):
        raise AssertionError("Unused CFF charstrings were not endchar-padded")
    cff_before.close(); cff_after.close()
    run([executable, "export-text", cff_original, clean / "cff-original.txt"])
    run([executable, "export-text", cff_subset, clean / "cff.txt"])
    if (clean / "cff.txt").read_bytes() != (clean / "cff-original.txt").read_bytes():
        raise AssertionError("CFF exported text changed")
    run([executable, "render", cff_original, 1, 240, 160, clean / "cff-original.png"])
    run([executable, "render", cff_subset, 1, 240, 160, clean / "cff.png"])
    with Image.open(clean / "cff-original.png") as co, Image.open(clean / "cff.png") as ci2:
        if co.tobytes() != ci2.tobytes():
            raise AssertionError("CFF rendered pixels changed")
    cff_generated = clean / "cff-generated.ofd"
    run([executable, "subset-fonts", cff_original, cff_generated])
    with zipfile.ZipFile(cff_generated) as cg4, zipfile.ZipFile(cff_subset) as cfs2:
        if cg4.testzip() is not None or any(cg4.read(n) != cfs2.read(n) for n in cg4.namelist()):
            raise AssertionError("CLI CFF cull output differs from committed sample")
    report["cff"] = {"originalBytes": len(cff_original_font), "subsetBytes": len(cff_font), "changedGlyphs": len(changed_cs)}

    # CFF collection: TTC payload is extracted to a standalone OTF face and culled.
    ccff_original = samples / "original-cff-collection.ofd"
    ccff_subset = samples / "subset-cff-collection.ofd"
    with zipfile.ZipFile(ccff_original) as cco, zipfile.ZipFile(ccff_subset) as ccs:
        if cco.testzip() is not None or ccs.testzip() is not None:
            raise AssertionError("CFF collection ZIP CRC failure")
        ccff_changed = [n for n in cco.namelist() if cco.read(n) != ccs.read(n)]
        ccff_parts = [n for n in ccff_changed if n.lower().endswith((".otf", ".otc", ".ttc"))]
        if len(ccff_parts) != 1 or len(ccff_changed) != 1:
            raise AssertionError("CFF collection package changed unexpected parts")
        ccff_original_font = cco.read(ccff_parts[0])
        ccff_font = ccs.read(ccff_parts[0])
    if struct.unpack(">I", ccff_original_font[:4])[0] != 0x74746366:
        raise AssertionError("Committed CFF collection source is not a TTC payload")
    if struct.unpack(">I", ccff_font[:4])[0] != 0x4F54544F:
        raise AssertionError("CFF collection subset payload is not a standalone OTTO sfnt")
    ccff_after = TTFont(__import__("io").BytesIO(ccff_font), lazy=False)
    ccff_after["CFF "].cff[0].CharStrings
    ccff_after.close()
    run([executable, "export-text", ccff_original, clean / "ccff-original.txt"])
    run([executable, "export-text", ccff_subset, clean / "ccff.txt"])
    if (clean / "ccff.txt").read_bytes() != (clean / "ccff-original.txt").read_bytes():
        raise AssertionError("CFF collection exported text changed")
    run([executable, "render", ccff_original, 1, 240, 160, clean / "ccff-original.png"])
    run([executable, "render", ccff_subset, 1, 240, 160, clean / "ccff.png"])
    with Image.open(clean / "ccff-original.png") as ccoi, Image.open(clean / "ccff.png") as cci:
        if ccoi.tobytes() != cci.tobytes():
            raise AssertionError("CFF collection rendered pixels changed")
    ccff_generated = clean / "ccff-generated.ofd"
    run([executable, "subset-fonts", ccff_original, ccff_generated])
    with zipfile.ZipFile(ccff_generated) as ccg, zipfile.ZipFile(ccff_subset) as ccs2:
        if ccg.testzip() is not None or any(ccg.read(n) != ccs2.read(n) for n in ccg.namelist()):
            raise AssertionError("CLI CFF collection output differs from committed sample")
    report["cffCollection"] = {"originalBytes": len(ccff_original_font), "subsetBytes": len(ccff_font)}

    # Non-CID CFF same-length cull (synthetic fixture) plus CLI equality.
    nc_original = samples / "original-cff-noncid.ofd"
    nc_subset = samples / "subset-cff-noncid.ofd"
    with zipfile.ZipFile(nc_original) as nco, zipfile.ZipFile(nc_subset) as ncs:
        if nco.testzip() is not None or ncs.testzip() is not None:
            raise AssertionError("Non-CID CFF ZIP CRC failure")
        nc_changed = [n for n in nco.namelist() if nco.read(n) != ncs.read(n)]
        nc_parts = [n for n in nc_changed if n.lower().endswith((".otf", ".ttf"))]
        if len(nc_parts) != 1 or len(nc_changed) != 1:
            raise AssertionError("Non-CID CFF package changed unexpected parts")
        nc_original_font = nco.read(nc_parts[0]); nc_font = ncs.read(nc_parts[0])
    if len(nc_font) >= len(nc_original_font):
        raise AssertionError("Non-CID CFF shortening did not reduce payload bytes")
    nc_before = TTFont(__import__("io").BytesIO(nc_original_font), lazy=False)
    nc_after = TTFont(__import__("io").BytesIO(nc_font), lazy=False)
    nc_cmap = nc_before.getBestCmap()
    for ch in ("A", "B"):
        name = nc_cmap[ord(ch)]
        if nc_before["CFF "].cff[0].CharStrings[name].bytecode != nc_after["CFF "].cff[0].CharStrings[name].bytecode:
            raise AssertionError(f"Non-CID used charstring changed: {ch}")
    c_name = nc_cmap[ord("C")]
    if not nc_after["CFF "].cff[0].CharStrings[c_name].bytecode.startswith(b"\x0e"):
        raise AssertionError("Non-CID unused charstring was not endchar-padded")
    nc_before.close(); nc_after.close()
    run([executable, "export-text", nc_original, clean / "nc-original.txt"])
    run([executable, "export-text", nc_subset, clean / "nc.txt"])
    if (clean / "nc.txt").read_bytes() != (clean / "nc-original.txt").read_bytes():
        raise AssertionError("Non-CID CFF exported text changed")
    run([executable, "render", nc_original, 1, 240, 160, clean / "nc-original.png"])
    run([executable, "render", nc_subset, 1, 240, 160, clean / "nc.png"])
    with Image.open(clean / "nc-original.png") as ncoi, Image.open(clean / "nc.png") as nci:
        if ncoi.tobytes() != nci.tobytes():
            raise AssertionError("Non-CID CFF rendered pixels changed")
    nc_generated = clean / "nc-generated.ofd"
    run([executable, "subset-fonts", nc_original, nc_generated])
    with zipfile.ZipFile(nc_generated) as ncg, zipfile.ZipFile(nc_subset) as ncs2:
        if ncg.testzip() is not None or any(ncg.read(n) != ncs2.read(n) for n in ncg.namelist()):
            raise AssertionError("CLI non-CID CFF output differs from committed sample")
    report["cffNonCid"] = {"fontBytes": len(nc_font)}

    generated = clean / "generated.ofd"
    run([executable, "subset-fonts", original, generated])
    with zipfile.ZipFile(generated) as g, zipfile.ZipFile(subset) as s:
        if g.testzip() is not None:
            raise AssertionError("Generated OFD ZIP CRC failure")
        if any(g.read(n) != s.read(n) for n in g.namelist()):
            raise AssertionError("CLI subset-fonts output differs from committed sample")
    no_overwrite = subprocess.run([str(executable), "subset-fonts", str(original), str(generated)], cwd=clean,
                                  env=app_env, capture_output=True, text=True, encoding="utf-8")
    if no_overwrite.returncode == 0:
        raise AssertionError("subset-fonts overwrote an existing target")
    report["checks"].append({"command": ["subset-fonts existing target refusal"], "exitCode": no_overwrite.returncode,
                             "expectedExitCode": "nonzero", "passed": True})
    if sha(original) != original_hash:
        raise AssertionError("Source OFD changed")
    report["cli"] = {"exportedTextEqual": True, "pixelsEqual": True, "pdfsValid": True,
                     "noOverwriteRefusalExit": no_overwrite.returncode}
    report["independentTools"] = {"python": sys.version.split()[0], "fonttools": __import__("fontTools").version,
                                  "Pillow": __import__("PIL").__version__}
    report["passed"] = True
except Exception as error:  # noqa: BLE001
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "font-subset-package-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Font subset package acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'font-subset-package-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)
