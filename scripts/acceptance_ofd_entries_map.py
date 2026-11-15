#!/usr/bin/env python3
"""Independent acceptance for the bounded OFD entriesmap.dat plaintext/ciphertext mapping-table structure
(GM/T 0099-2020 附录 C 图 C.3). This is a STRUCTURE-ONLY increment: it independently hand-builds the canonical
entriesmap.dat byte-for-byte from the documented OfdXml serialization convention, requires the published
build-entries-map CLI output (and the committed samples) to equal those bytes exactly, independently re-parses
the committed samples with xml.etree to confirm every EncryptEntry Path/EPath/DecryptSeedLoc attribute, checks
round-trip byte-stability, verbatim (never-trimmed) attribute carriage and non-canonical normalization, and
probes ~24 malformed inputs / bad specs that must refuse with exit 1. No product code is reused; no crypto is
performed here. ID/Path/EPath/DecryptSeedLoc are carried as opaque ST_Loc container references (ID matches the
increment-300 Encryptions.xml EncryptInfo ID; DecryptSeedLoc points at increment-299 decryptseed.dat); no path
is resolved, no OFD document is encrypted, no real key/certificate is read, no network access."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import xml.etree.ElementTree as ET

NS = "http://www.ofdspec.org/2016"
Q = "{" + NS + "}"
DECL = '<?xml version="1.0" encoding="utf-8"?>'
STANDARD = "GM/T 0099-2020 附录 C 图 C.3 (entriesmap.dat 明密文映射表文件)"
SCOPE = ("Bounded OFD entriesmap.dat plaintext/ciphertext mapping-table structure (GM/T 0099-2020 附录 C 图 C.3): "
         "EncryptEntries/EncryptEntry read+write; NOT crypto, NOT the OFD encryption container orchestration "
         "(OFDEncryptor/OFDDecryptor), NOT package integration, content encryption/decryption or integrity "
         "protection. ID/Path/EPath/DecryptSeedLoc are opaque ST_Loc container references; ID matches the "
         "Encryptions.xml EncryptInfo ID (increment 300) and DecryptSeedLoc points at decryptseed.dat "
         "(increment 299). Synthetic metadata only; no real keys, certificates or documents are read.")

# Synthetic mapping metadata only. Each entry is (Path, EPath, DecryptSeedLoc?) — opaque ST_Loc container
# references. No path is resolved, no key material/certificate/document content is parsed. DecryptSeedLoc
# absent means the entry uses the common key data declared by the parent EncryptInfo (increment 300).
E1 = ("/Doc_0/Res/image.png", "/Doc_0/Res/image.png.enc", None)
E2 = ("/Doc_0/Pages/Page_0/Content.xml", "/Doc_0/Pages/Page_0/Content.xml.enc", "decryptseed-2.dat")
E3 = ("/文档_0/资源/图片.png", "/文档_0/资源/图片.png.enc", None)
SINGLE_ID, SINGLE_ENTRIES = "1", [E1]
MULTI_ID, MULTI_ENTRIES = "1", [E1, E2, E3]


def sha(data):
    return hashlib.sha256(data).hexdigest()


def esc_attr(s):
    # .NET XmlWriter attribute escaping: & < > " are escaped; ' stays literal (attributes are double-quoted).
    return s.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;").replace('"', "&quot;")


def canonical_xml(ident, entries):
    """Independently hand-build the canonical entriesmap.dat bytes per the documented OfdXml convention:
    double-quote declaration, ofd prefix, root attribute ID then xmlns:ofd, EncryptEntry[] children; each
    EncryptEntry attributes Path, EPath, DecryptSeedLoc? and no children/text (self-closing); compact, empty
    root self-closing, no trailing newline. Attribute values are carried VERBATIM (never trimmed). Derived
    from the spec/components, NOT from the C# implementation."""
    if not entries:
        return (DECL + '<ofd:EncryptEntries ID="%s" xmlns:ofd="%s" />' % (esc_attr(ident), NS)).encode("utf-8")
    parts = [DECL, '<ofd:EncryptEntries ID="%s" xmlns:ofd="%s">' % (esc_attr(ident), NS)]
    for path, epath, seed in entries:
        attrs = ' Path="%s" EPath="%s"' % (esc_attr(path), esc_attr(epath))
        if seed is not None:
            attrs += ' DecryptSeedLoc="%s"' % esc_attr(seed)
        parts.append("<ofd:EncryptEntry%s />" % attrs)
    parts.append("</ofd:EncryptEntries>")
    return "".join(parts).encode("utf-8")


def write_spec(path, ident, entries):
    spec = {"id": ident, "entries": [{"path": p, "ePath": e, "decryptSeedLoc": s} for p, e, s in entries]}
    path.write_text(json.dumps(spec, ensure_ascii=False), encoding="utf-8")


def entry_report(e):
    return {"Path": e[0], "EPath": e[1], "DecryptSeedLoc": e[2]}


def build_report(ident, entries, canonical):
    return {"Kind": "EntriesMapBuild", "Standard": STANDARD, "Id": ident, "EntryCount": len(entries),
            "Xml": canonical.decode("utf-8"), "XmlBytes": len(canonical), "XmlSha256": sha(canonical),
            "RoundTripMatches": True, "CryptographicStatus": "STRUCTURE_ONLY", "Scope": SCOPE}


def inspect_report(ident, entries, raw, canonical):
    return {"Kind": "EntriesMap", "Standard": STANDARD, "Id": ident, "EntryCount": len(entries),
            "Entries": [entry_report(e) for e in entries],
            "InputBytes": len(raw), "InputSha256": sha(raw),
            "CanonicalBytes": len(canonical), "CanonicalSha256": sha(canonical),
            "RoundTripMatches": raw == canonical, "CryptographicStatus": "STRUCTURE_ONLY", "Scope": SCOPE}


def independent_parse_check(path, ident, entries):
    root = ET.parse(path).getroot()
    assert root.tag == Q + "EncryptEntries", root.tag
    assert root.get("ID") == ident
    assert len(root) == len(entries), "unexpected child count"
    for el, (p, e, s) in zip(root.findall(Q + "EncryptEntry"), entries):
        assert el.get("Path") == p
        assert el.get("EPath") == e
        assert el.get("DecryptSeedLoc") == s
        assert len(el) == 0, "EncryptEntry must be attribute-only (no child elements)"
        assert (el.text is None or el.text.strip() == ""), "EncryptEntry must carry no text"
        assert set(el.attrib) <= {"Path", "EPath", "DecryptSeedLoc"}, el.attrib


def emit_samples(repo):
    out = repo / "samples/documents/ofd-entries-map"
    out.mkdir(parents=True, exist_ok=True)
    single = canonical_xml(SINGLE_ID, SINGLE_ENTRIES)
    multi = canonical_xml(MULTI_ID, MULTI_ENTRIES)
    (out / "single-entries-map.xml").write_bytes(single)
    (out / "multi-entries-map.xml").write_bytes(multi)
    model = {
        "Kind": "OfdEntriesMapKnownAnswer",
        "Standard": STANDARD,
        "Note": ("Synthetic OFD entriesmap.dat plaintext/ciphertext mapping-table fixtures (GM/T 0099-2020 "
                 "附录 C 图 C.3). Each .xml is the canonical compact UTF-8 (no BOM) XML the published "
                 "build-entries-map CLI must reproduce byte-for-byte, independently hand-built here from the "
                 "spec/components. Single is one EncryptEntry (image.png -> image.png.enc, common key data); "
                 "Multi adds a Content.xml entry with its own DecryptSeedLoc and a UTF-8 path entry. "
                 "ID/Path/EPath/DecryptSeedLoc are opaque ST_Loc container references (ID matches the "
                 "increment-300 Encryptions.xml EncryptInfo ID; DecryptSeedLoc points at increment-299 "
                 "decryptseed.dat); this structure layer performs NO crypto, resolves NO path, reads NO real "
                 "key/certificate/document, and is NOT the OFD encryption container orchestration "
                 "(OFDEncryptor/OFDDecryptor) or package integration."),
        "Single": {"Id": SINGLE_ID, "EntryCount": len(SINGLE_ENTRIES), "Xml": single.decode("utf-8"),
                   "XmlBytes": len(single), "XmlSha256": sha(single)},
        "Multi": {"Id": MULTI_ID, "EntryCount": len(MULTI_ENTRIES), "Xml": multi.decode("utf-8"),
                  "XmlBytes": len(multi), "XmlSha256": sha(multi)},
        "CryptographicStatus": "STRUCTURE_ONLY",
    }
    (out / "ofd-entries-map-kat.json").write_text(json.dumps(model, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    (out / "README.md").write_text(README, encoding="utf-8")
    print("emitted samples to", out)
    print("single-entries-map.xml", len(single), sha(single))
    print("multi-entries-map.xml", len(multi), sha(multi))


README = """# OFD entriesmap.dat 明密文映射表文件结构样例（合成）

本目录是**有界 OFD entriesmap.dat 明密文映射表结构层**（GM/T 0099-2020 附录 C 图 C.3）的合成夹具，
对应 `Ofdrw.Tool.OfdEntriesMap` 与 CLI `inspect-entries-map` / `build-entries-map`。

- `single-entries-map.xml`：单条映射，`EncryptEntries ID="1"`，一个
  `EncryptEntry Path="/Doc_0/Res/image.png" EPath="/Doc_0/Res/image.png.enc"`（无 `DecryptSeedLoc`，
  表示使用父 `EncryptInfo` 声明的公共密钥数据）。
- `multi-entries-map.xml`：在 single 之上追加两条映射——`Content.xml` 条目带自有
  `DecryptSeedLoc="decryptseed-2.dat"`，以及 UTF-8 路径条目 `/文档_0/资源/图片.png`，共 3 条。
- `ofd-entries-map-kat.json`：两个夹具的规范 XML、字节数、SHA-256、`Id`/`EntryCount`。

`ID`/`Path`/`EPath`/`DecryptSeedLoc` 是**不透明 ST_Loc 容器引用**：`ID` 与增量 300 `Encryptions.xml`
的 `EncryptInfo ID` 对应，`DecryptSeedLoc` 指向增量 299 `decryptseed.dat`。本结构层**不解析任何路径、
不做任何密码学**，不读取任何真实密钥/证书/文档，无网络。属性值**逐字携带（绝不裁剪）**，
因此不透明容器路径可逐字节往返。

规范序列化约定（`OfdXml.Serialize`）：紧凑、UTF-8 无 BOM、双引号声明、`ofd` 前缀、根属性顺序
`ID` 后接 `xmlns:ofd`、子元素 `EncryptEntry[]`；每个 `EncryptEntry` 属性顺序 `Path`/`EPath`/`DecryptSeedLoc?`，
无子元素/文本（自闭合）；空根（零条目）自闭合 `<ofd:EncryptEntries ID="…" xmlns:ofd="…" />`、无尾随换行。
`ToXml(Parse(规范样例))` 与样例逐字节相等；非规范输入（属性/子元素乱序、异前缀、单引号声明、空白填充）
被归一化到该规范形式，但属性值内的前后空白被逐字保留。

复现：`python scripts/acceptance_ofd_entries_map.py --emit-samples`（写出本目录），
或 `--published <dir> --work-dir <new> --dotnet-root <sdk>` 对发布 CLI 做独立逐字节核验。
**这不是** OFD 文档加密容器编排（`OFDEncryptor`/`OFDDecryptor`）、包集成、内容加解密或完整性保护——
那些是后续增量。
"""


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--published", type=Path)
    ap.add_argument("--work-dir", type=Path)
    ap.add_argument("--dotnet-root", type=Path)
    ap.add_argument("--emit-samples", action="store_true")
    a = ap.parse_args()
    repo = Path(__file__).resolve().parents[1]
    if a.emit_samples:
        emit_samples(repo)
        return
    if not (a.published and a.work_dir and a.dotnet_root):
        ap.error("--published, --work-dir and --dotnet-root are required (or --emit-samples)")
    published = a.published.resolve()
    work = a.work_dir.resolve()
    if work.exists():
        ap.error("--work-dir must not already exist")
    work.mkdir(parents=True)
    clean, empty = work / "clean", work / "empty-path"
    clean.mkdir()
    empty.mkdir()
    samples = repo / "samples/documents/ofd-entries-map"
    report = {"platform": sys.platform, "checks": []}
    app_env = {"DOTNET_ROOT": str(a.dotnet_root.resolve()), "PATH": str(empty),
               "LANG": "C.UTF-8", "DOTNET_CLI_TELEMETRY_OPTOUT": "1"}
    if os.name == "nt":
        app_env["SystemRoot"] = os.environ["SystemRoot"]
    executable = published / ("Ofdrw.Cli.exe" if os.name == "nt" else "Ofdrw.Cli")

    def run(command, expected=0):
        result = subprocess.run([str(x) for x in command], cwd=clean, env=app_env, capture_output=True, text=True, encoding="utf-8", errors="replace")
        report["checks"].append({"command": [str(x) for x in command], "exitCode": result.returncode,
                                 "expectedExitCode": expected, "passed": result.returncode == expected})
        if result.returncode != expected:
            raise AssertionError(f"Unexpected exit {result.returncode}: {command}\n{result.stdout}\n{result.stderr}")
        return result

    def equal(label, cli, expected):
        if cli != expected:
            raise AssertionError(f"{label} differs from independent computation:\nCLI={cli}\nEXP={expected}")

    def build_check(label, ident, entries):
        canonical = canonical_xml(ident, entries)
        spec = work / (label + ".json")
        out = work / (label + ".xml")
        write_spec(spec, ident, entries)
        cli = json.loads(run([executable, "build-entries-map", spec, out]).stdout)
        assert out.read_bytes() == canonical, f"{label}: CLI canonical bytes differ from independent hand-build"
        expected = build_report(ident, entries, canonical)
        equal(label + " report", {k: v for k, v in cli.items() if k != "OutputFile"}, expected)
        assert cli["OutputFile"] and Path(cli["OutputFile"]).read_bytes() == canonical
        icli = json.loads(run([executable, "inspect-entries-map", out]).stdout)
        equal(label + " inspect", icli, inspect_report(ident, entries, canonical, canonical))
        return canonical

    try:
        single = canonical_xml(SINGLE_ID, SINGLE_ENTRIES)
        multi = canonical_xml(MULTI_ID, MULTI_ENTRIES)

        # 1) build-entries-map on both KAT mappings: independent hand-built bytes + exact report equality.
        build_check("kat-single", SINGLE_ID, SINGLE_ENTRIES)
        build_check("kat-multi", MULTI_ID, MULTI_ENTRIES)

        # 2) committed samples must equal the independent hand-build byte-for-byte.
        assert (samples / "single-entries-map.xml").read_bytes() == single, "committed single-entries-map.xml differs"
        assert (samples / "multi-entries-map.xml").read_bytes() == multi, "committed multi-entries-map.xml differs"

        # 3) inspect committed samples: exact report equality (RoundTripMatches true).
        cli = json.loads(run([executable, "inspect-entries-map", samples / "single-entries-map.xml"]).stdout)
        equal("inspect committed single", cli, inspect_report(SINGLE_ID, SINGLE_ENTRIES, single, single))
        cli = json.loads(run([executable, "inspect-entries-map", samples / "multi-entries-map.xml"]).stdout)
        equal("inspect committed multi", cli, inspect_report(MULTI_ID, MULTI_ENTRIES, multi, multi))

        # 4) independently re-parse the committed samples with xml.etree (attribute-only structure).
        independent_parse_check(samples / "single-entries-map.xml", SINGLE_ID, SINGLE_ENTRIES)
        independent_parse_check(samples / "multi-entries-map.xml", MULTI_ID, MULTI_ENTRIES)

        # 5) committed kat.json must equal the independent computation.
        committed = json.loads((samples / "ofd-entries-map-kat.json").read_text(encoding="utf-8"))
        assert committed["Kind"] == "OfdEntriesMapKnownAnswer" and committed["CryptographicStatus"] == "STRUCTURE_ONLY"
        assert committed["Standard"] == STANDARD
        cs = committed["Single"]
        assert cs["Xml"].encode("utf-8") == single and cs["XmlSha256"] == sha(single) and cs["Id"] == "1" and cs["EntryCount"] == 1
        cm = committed["Multi"]
        assert cm["Xml"].encode("utf-8") == multi and cm["XmlSha256"] == sha(multi) and cm["Id"] == "1" and cm["EntryCount"] == 3

        # 6) second independent fixture: opaque non-numeric UTF-8 ID, verbatim padded path (NOT trimmed),
        #    XML-special characters requiring escaping, a seeded entry and a UTF-8 path entry.
        id2 = "op-éñ"
        entries2 = [("  /Doc_0/Res/a&b.png  ", "/Doc_0/Res/a&b.png.enc", None),
                    ("/文档_0/资源/图片.png", "/文档_0/资源/图片.png.enc", "seed-2.dat"),
                    ('/x"y<z>', "/x.enc", None)]
        canonical2 = canonical_xml(id2, entries2)
        spec2 = work / "fixture2.json"
        out2 = work / "fixture2.xml"
        write_spec(spec2, id2, entries2)
        cli = json.loads(run([executable, "build-entries-map", spec2, out2]).stdout)
        assert out2.read_bytes() == canonical2, "fixture2 canonical bytes differ (verbatim/escape/UTF-8)"
        equal("fixture2 report", {k: v for k, v in cli.items() if k != "OutputFile"}, build_report(id2, entries2, canonical2))
        independent_parse_check(out2, id2, entries2)
        icli = json.loads(run([executable, "inspect-entries-map", out2]).stdout)
        assert icli["Entries"][0]["Path"] == "  /Doc_0/Res/a&b.png  ", "padded path must be preserved verbatim"

        # 6b) empty EncryptEntries root (zero entries) self-closes and round-trips.
        empty_canonical = canonical_xml("1", [])
        espec = work / "empty.json"
        eout = work / "empty.xml"
        write_spec(espec, "1", [])
        cli = json.loads(run([executable, "build-entries-map", espec, eout]).stdout)
        assert eout.read_bytes() == empty_canonical, "empty-root canonical bytes differ"
        equal("empty report", {k: v for k, v in cli.items() if k != "OutputFile"}, build_report("1", [], empty_canonical))
        independent_parse_check(eout, "1", [])

        # 7) non-canonical input (reordered attrs, foreign prefix, single-quote decl, pretty whitespace) must
        #    parse and normalize to the same canonical bytes; RoundTripMatches false on raw.
        reordered = ("<?xml version='1.0' encoding='utf-8'?><ns0:EncryptEntries xmlns:ns0=\"" + NS + "\" ID=\"1\">"
                     "<ns0:EncryptEntry EPath=\"/Doc_0/Res/image.png.enc\" Path=\"/Doc_0/Res/image.png\" /></ns0:EncryptEntries>")
        rc = work / "reordered.xml"
        rc.write_bytes(reordered.encode("utf-8"))
        cli = json.loads(run([executable, "inspect-entries-map", rc]).stdout)
        assert cli["RoundTripMatches"] is False and cli["CanonicalSha256"] == sha(single)
        pretty = (DECL + "\n<ofd:EncryptEntries ID=\"1\" xmlns:ofd=\"" + NS + "\">\n  "
                  "<ofd:EncryptEntry Path=\"/Doc_0/Res/image.png\" EPath=\"/Doc_0/Res/image.png.enc\" />\n</ofd:EncryptEntries>")
        pp = work / "pretty.xml"
        pp.write_bytes(pretty.encode("utf-8"))
        cli = json.loads(run([executable, "inspect-entries-map", pp]).stdout)
        assert cli["RoundTripMatches"] is False and cli["CanonicalSha256"] == sha(single)
        # A padded attribute value in otherwise-canonical form is preserved verbatim (RoundTripMatches true).
        padded = canonical_xml("1", [("  p  ", "e", None)])
        pd = work / "padded.xml"
        pd.write_bytes(padded)
        cli = json.loads(run([executable, "inspect-entries-map", pd]).stdout)
        assert cli["RoundTripMatches"] is True and cli["Entries"][0]["Path"] == "  p  "

        # 8) refusal probes (all exit 1).
        def bad_xml(name, text):
            p = work / (name + ".xml")
            p.write_text(text, encoding="utf-8")
            run([executable, "inspect-entries-map", p], expected=1)

        def enc(inner, attrs='ID="1"'):
            return DECL + '<ofd:EncryptEntries ' + attrs + ' xmlns:ofd="' + NS + '">' + inner + '</ofd:EncryptEntries>'

        entry = '<ofd:EncryptEntry Path="p" EPath="e" />'
        bad_xml("r-notxml", "not xml at all")
        bad_xml("r-wrongroot", DECL + '<ofd:Wrong xmlns:ofd="' + NS + '" />')
        bad_xml("r-foreign-ns", DECL + '<ofd:EncryptEntries ID="1" xmlns:ofd="http://example.com/other">' + entry + '</ofd:EncryptEntries>')
        bad_xml("r-missing-id", enc(entry, attrs=''))
        bad_xml("r-empty-id", enc(entry, attrs='ID=""'))
        bad_xml("r-root-unknown-attr", enc(entry, attrs='ID="1" Bogus="x"'))
        bad_xml("r-root-unknown-child", enc(entry + '<ofd:Bogus />'))
        bad_xml("r-root-mixed-text", enc('stray' + entry))
        bad_xml("r-entry-no-path", enc('<ofd:EncryptEntry EPath="e" />'))
        bad_xml("r-entry-no-epath", enc('<ofd:EncryptEntry Path="p" />'))
        bad_xml("r-entry-empty-path", enc('<ofd:EncryptEntry Path="" EPath="e" />'))
        bad_xml("r-entry-empty-epath", enc('<ofd:EncryptEntry Path="p" EPath="" />'))
        bad_xml("r-entry-empty-seed", enc('<ofd:EncryptEntry Path="p" EPath="e" DecryptSeedLoc="" />'))
        bad_xml("r-entry-unknown-attr", enc('<ofd:EncryptEntry Path="p" EPath="e" Bogus="x" />'))
        bad_xml("r-entry-child", enc('<ofd:EncryptEntry Path="p" EPath="e"><ofd:Child /></ofd:EncryptEntry>'))
        bad_xml("r-entry-text", enc('<ofd:EncryptEntry Path="p" EPath="e">text</ofd:EncryptEntry>'))
        bad_xml("r-dtd", DECL + '<!DOCTYPE x [<!ENTITY a SYSTEM "file:///never-read">]><ofd:EncryptEntries ID="1" xmlns:ofd="' + NS + '">&a;</ofd:EncryptEntries>')

        # build-side spec refusals.
        def bad_spec(name, spec):
            p = work / (name + ".json")
            p.write_text(json.dumps(spec, ensure_ascii=False), encoding="utf-8")
            run([executable, "build-entries-map", p], expected=1)

        bad_spec("b-missing-id", {"entries": [{"path": "p", "ePath": "e"}]})
        bad_spec("b-empty-id", {"id": "", "entries": [{"path": "p", "ePath": "e"}]})
        bad_spec("b-entry-no-path", {"id": "1", "entries": [{"ePath": "e"}]})
        bad_spec("b-entry-no-epath", {"id": "1", "entries": [{"path": "p"}]})
        bad_spec("b-entry-empty-path", {"id": "1", "entries": [{"path": "", "ePath": "e"}]})
        bad_spec("b-entry-empty-epath", {"id": "1", "entries": [{"path": "p", "ePath": ""}]})
        bad_spec("b-entry-empty-seed", {"id": "1", "entries": [{"path": "p", "ePath": "e", "decryptSeedLoc": ""}]})
        bad_spec("b-not-object", [])
        # Output file already exists -> FileMode.CreateNew refuses (exit 1).
        exists_spec = work / "exists.json"
        exists_out = work / "exists.xml"
        write_spec(exists_spec, "1", [E1])
        run([executable, "build-entries-map", exists_spec, exists_out])
        run([executable, "build-entries-map", exists_spec, exists_out], expected=1)
        # CLI argument-count refusals.
        run([executable, "inspect-entries-map"], expected=1)
        run([executable, "build-entries-map"], expected=1)

        report["independent"] = {"singleSha256": sha(single), "singleBytes": len(single),
                                 "multiSha256": sha(multi), "multiBytes": len(multi),
                                 "fixture2Sha256": sha(canonical2), "emptySha256": sha(empty_canonical)}
        report["passed"] = True
    except Exception as error:  # noqa: BLE001
        report["failure"] = f"{type(error).__name__}: {error}"
    finally:
        (work / "ofd-entries-map-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(f"OFD entries-map acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'ofd-entries-map-acceptance.json'}")
        if not report.get("passed"):
            sys.exit(1)


if __name__ == "__main__":
    main()