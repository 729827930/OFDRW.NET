#!/usr/bin/env python3
"""Independent validation of the first TrueType glyph-ID-preserving subset sample.
Checks sfnt directory checksums, head.checkSumAdjustment, glyph order/cmap/hmtx equality,
used-glyph outline equality and empty unused glyphs via FontTools. No font writing/network."""
import argparse
import json
import struct
import sys
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument("--work-dir", required=True, help="Must not already exist")
args = parser.parse_args()
root = Path(__file__).resolve().parent.parent
work = Path(args.work_dir).resolve()
if work.exists():
    parser.error("--work-dir must not already exist")
work.mkdir(parents=True)
samples = root / "samples" / "documents" / "ttf-subset"
original = root / "tests" / "Ofdrw.Tests" / "Fixtures" / "Composition" / "overlap-wide.ttf"
subset = samples / "subset.ttf"
report_path = samples / "report.json"
report = {"platform": sys.platform, "checks": [], "passed": False}


def checksum(data):
    data = data + b"\0" * ((4 - len(data) % 4) % 4)
    return sum(struct.unpack(">%dI" % (len(data) // 4), data)) & 0xFFFFFFFF


def parse_tables(data):
    version, count = struct.unpack(">IH", data[:6])
    if version not in (0x00010000, 0x74727565):
        raise AssertionError("Not a TrueType sfnt font")
    tables = {}
    for i in range(count):
        at = 12 + 16 * i
        tag = data[at:at + 4].decode("ascii")
        check, offset, length = struct.unpack(">III", data[at + 4:at + 16])
        if offset + length > len(data):
            raise AssertionError(f"Table {tag} extent exceeds font")
        if tag in tables:
            raise AssertionError("Duplicate table tag")
        tables[tag] = (check, offset, length)
    return version, count, tables


def verify_font(data):
    version, count, tables = parse_tables(data)
    directory_ok = True
    for tag, (check, offset, length) in tables.items():
        body = bytearray(data[offset:offset + length])
        if tag == "head":
            body[8:12] = b"\0\0\0\0"
        if checksum(bytes(body)) != check:
            directory_ok = False
            raise AssertionError(f"Table {tag} checksum mismatch")
    total = checksum(bytes(data))
    if total != 0xB1B0AFBA:
        raise AssertionError("Whole-font checksum with head adjustment is not 0xB1B0AFBA")
    head = tables["head"][1]
    adjustment = struct.unpack(">I", data[head + 8:head + 12])[0]
    return {"version": version, "tables": count, "checkSumAdjustment": adjustment, "directoryChecksumsValid": directory_ok}


try:
    from fontTools.ttLib import TTFont
    original_bytes = original.read_bytes()
    subset_bytes = subset.read_bytes()
    committed = json.loads(report_path.read_text(encoding="utf-8"))
    if not subset_bytes or len(subset_bytes) >= len(original_bytes):
        raise AssertionError("Subset font is not smaller than the original")
    sfnt = verify_font(subset_bytes)
    report["sfnt"] = sfnt

    before = TTFont(original, lazy=False)
    after = TTFont(subset, lazy=False)
    if before.getGlyphOrder() != after.getGlyphOrder():
        raise AssertionError("Glyph order changed")
    if before["maxp"].numGlyphs != after["maxp"].numGlyphs or after["maxp"].numGlyphs != committed["GlyphCount"]:
        raise AssertionError("Glyph count changed")
    if dict(before.getBestCmap()) != dict(after.getBestCmap()):
        raise AssertionError("Cmap changed")
    if before["cmap"].compile(before) != after["cmap"].compile(after):
        raise AssertionError("Serialized cmap bytes changed")
    if list(before["hmtx"].metrics.items()) != list(after["hmtx"].metrics.items()):
        raise AssertionError("Hmtx metrics changed")
    used = set(committed["UsedGlyphs"])
    if 0 not in used:
        raise AssertionError("Subset report must retain glyph zero")
    if any(g < 0 or g >= after["maxp"].numGlyphs for g in used):
        raise AssertionError("Reported used glyph ID is out of range")
    if committed["KeptGlyphs"] != len(used) or committed["RemovedGlyphs"] != after["maxp"].numGlyphs - len(used):
        raise AssertionError("Reported kept/removed glyph counts are inconsistent")
    if committed["NewBytes"] != len(subset_bytes) or committed["OriginalBytes"] != len(original_bytes):
        raise AssertionError("Reported byte sizes are inconsistent")
    original_glyf = before["glyf"]
    subset_glyf = after["glyf"]
    order = before.getGlyphOrder()
    empty = []
    outlines_same = []
    for glyph_id, name in enumerate(order):
        if glyph_id in used:
            o = original_glyf[name]
            s = subset_glyf[name]
            if o.numberOfContours != s.numberOfContours:
                raise AssertionError(f"Used glyph contours changed: {name}")
            if o.getCoordinates(original_glyf)[0] != s.getCoordinates(subset_glyf)[0]:
                raise AssertionError(f"Used glyph coordinates changed: {name}")
            outlines_same.append(glyph_id)
        else:
            glyph = subset_glyf[name]
            if glyph.numberOfContours != 0:
                raise AssertionError(f"Unused glyph still has contours: {name}")
            coords, ends, flags = glyph.getCoordinates(subset_glyf)
            if len(coords) != 0 or len(ends) != 0:
                raise AssertionError(f"Unused glyph still has points: {name}")
            empty.append(glyph_id)
    report["fonts"] = {"glyphCount": after["maxp"].numGlyphs, "usedGlyphs": sorted(used),
                       "emptyGlyphs": empty, "usedOutlinesSame": outlines_same,
                       "originalBytes": len(original_bytes), "subsetBytes": len(subset_bytes)}
    report["independentTools"] = {"python": sys.version.split()[0], "fonttools": __import__("fontTools").version}
    after.close()
    before.close()
    report["passed"] = True
except Exception as error:  # noqa: BLE001
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "ttf-subset-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"TTF subset acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'ttf-subset-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)
