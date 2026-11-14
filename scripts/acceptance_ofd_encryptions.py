#!/usr/bin/env python3
"""Independent acceptance for the bounded OFD Encryptions.xml decryption-entry descriptor structure
(GM/T 0099-2020 附录 C.3). This is a STRUCTURE-ONLY increment: it independently hand-builds the canonical
Encryptions.xml byte-for-byte from the documented OfdXml serialization convention, requires the published
build-encryptions CLI output (and the committed samples) to equal those bytes exactly, independently
re-parses the committed samples with xml.etree to confirm every attribute/child/Base64 payload, checks
round-trip byte-stability and non-canonical normalization, and probes ~24 malformed/oversized inputs that
must refuse with exit 1. No product code is reused; no crypto is performed here. DecryptSeedLoc/EntriesMapLoc/
ID are carried as opaque container references (to increment-299 decryptseed.dat / increment-301 entriesmap.dat);
no path is resolved, no OFD document is encrypted, no real key/certificate is read, no network access."""
import argparse
import base64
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
STANDARD = "GM/T 0099-2020 附录 C.3 (Encryptions.xml 解密入口文件)"
SCOPE = ("Bounded OFD Encryptions.xml decryption-entry descriptor structure (GM/T 0099-2020 附录 C.3): "
         "Encryptions/EncryptInfo/Provider/Parameters/Parameter read+write; NOT crypto, NOT the OFD encryption "
         "container orchestration (OFDEncryptor/OFDDecryptor), NOT entriesmap.dat content, NOT package "
         "integration, content encryption/decryption or integrity protection. DecryptSeedLoc/EntriesMapLoc/ID "
         "are opaque references to decryptseed.dat (increment 299) / entriesmap.dat (increment 301). Synthetic "
         "metadata only; no real keys, certificates or documents are read.")

EXTEND = bytes.fromhex("0102030405")

# Synthetic descriptor metadata only. Provider/Parameters are opaque extension metadata; the locators are
# opaque container references. No key material, certificate or document content is parsed or resolved.
INFO1 = {
    "id": "1", "relative": None,
    "provider": {"name": "ofdrw-crypto", "company": "ofdrw.org", "version": "2.5.0", "protocolVer": None, "extendData": None},
    "scope": "All", "parameters": None, "encryptDate": "2021-07-13T18:10:12",
    "seedLoc": "decryptseed.dat", "mapLoc": "entriesmap.dat",
}
INFO2 = {
    "id": "2", "relative": "1",
    "provider": {"name": "合成-加密器", "company": "示例公司", "version": "1.0", "protocolVer": "2.0", "extendData": EXTEND},
    "scope": "All",
    "parameters": [("algorithm", "string", "SM4-CBC"), ("名字", None, "值-éñ"), ("empty", None, None)],
    "encryptDate": "2022-01-02T03:04:05",
    "seedLoc": "decryptseed-2.dat", "mapLoc": "entriesmap-2.dat",
}


def sha(data):
    return hashlib.sha256(data).hexdigest()


def b64(data):
    return base64.b64encode(data).decode("ascii")


def esc_attr(s):
    return s.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;").replace('"', "&quot;")


def esc_text(s):
    return s.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;").replace("\r", "&#13;")


def norm_value(v):
    v = v.strip() if v is not None else None
    return v if v else None


def max_id(infos):
    """Independent mirror of upstream Encryptions.maxID: largest numeric ID, else 0 (int32 range)."""
    result = 0
    for info in infos:
        try:
            v = int(info["id"])
        except ValueError:
            continue
        if -2147483648 <= v <= 2147483647 and v > result:
            result = v
    return result


def canonical_xml(infos):
    """Independently hand-build the canonical Encryptions.xml bytes per the documented OfdXml convention:
    double-quote declaration, ofd prefix, root xmlns:ofd, EncryptInfo[] children; EncryptInfo attributes
    ID/Relative? then children Provider/EncryptScope/Parameters?/EncryptDate?/DecryptSeedLoc/EntriesMapLoc;
    Provider attributes Name/Company?/Version?/ProtocolVer? then optional ExtendData; Parameters children
    Parameter[] (Name/Type? then trimmed text Value, empty/absent -> self-closing); compact, self-closing
    empty elements, no trailing newline. Derived from the spec/components, NOT from the C# implementation."""
    if not infos:
        return (DECL + '<ofd:Encryptions xmlns:ofd="%s" />' % NS).encode("utf-8")
    parts = [DECL, '<ofd:Encryptions xmlns:ofd="%s">' % NS]
    for info in infos:
        attrs = ' ID="%s"' % esc_attr(info["id"])
        if info["relative"] is not None:
            attrs += ' Relative="%s"' % esc_attr(info["relative"])
        parts.append("<ofd:EncryptInfo%s>" % attrs)
        p = info["provider"]
        pattrs = ' Name="%s"' % esc_attr(p["name"])
        if p["company"] is not None:
            pattrs += ' Company="%s"' % esc_attr(p["company"])
        if p["version"] is not None:
            pattrs += ' Version="%s"' % esc_attr(p["version"])
        if p["protocolVer"] is not None:
            pattrs += ' ProtocolVer="%s"' % esc_attr(p["protocolVer"])
        if p["extendData"] is not None:
            parts.append("<ofd:Provider%s><ofd:ExtendData>%s</ofd:ExtendData></ofd:Provider>" % (pattrs, b64(p["extendData"])))
        else:
            parts.append("<ofd:Provider%s />" % pattrs)
        parts.append("<ofd:EncryptScope>%s</ofd:EncryptScope>" % esc_text(info["scope"]))
        params = info["parameters"]
        if params is not None:
            if not params:
                parts.append("<ofd:Parameters />")
            else:
                parts.append("<ofd:Parameters>")
                for n, t, v in params:
                    peattrs = ' Name="%s"' % esc_attr(n)
                    if t is not None:
                        peattrs += ' Type="%s"' % esc_attr(t)
                    vv = norm_value(v)
                    if vv:
                        parts.append('<ofd:Parameter%s>%s</ofd:Parameter>' % (peattrs, esc_text(vv)))
                    else:
                        parts.append('<ofd:Parameter%s />' % peattrs)
                parts.append("</ofd:Parameters>")
        if info["encryptDate"] is not None:
            parts.append("<ofd:EncryptDate>%s</ofd:EncryptDate>" % esc_text(info["encryptDate"]))
        parts.append("<ofd:DecryptSeedLoc>%s</ofd:DecryptSeedLoc>" % esc_text(info["seedLoc"]))
        parts.append("<ofd:EntriesMapLoc>%s</ofd:EntriesMapLoc>" % esc_text(info["mapLoc"]))
        parts.append("</ofd:EncryptInfo>")
    parts.append("</ofd:Encryptions>")
    return "".join(parts).encode("utf-8")


def write_spec(path, infos):
    spec = {"encryptInfos": [{
        "id": info["id"], "relative": info["relative"],
        "provider": {"name": p["name"], "company": p["company"], "version": p["version"],
                     "protocolVer": p["protocolVer"],
                     "extendDataHex": (p["extendData"].hex() if p["extendData"] is not None else None)},
        "encryptScope": info["scope"],
        "parameters": ([{"name": n, "type": t, "value": v} for n, t, v in info["parameters"]]
                       if info["parameters"] is not None else None),
        "encryptDate": info["encryptDate"], "decryptSeedLoc": info["seedLoc"], "entriesMapLoc": info["mapLoc"],
    } for info in infos for p in [info["provider"]]]}
    path.write_text(json.dumps(spec, ensure_ascii=False), encoding="utf-8")


def provider_report(p):
    return {"Name": p["name"], "Company": p["company"], "Version": p["version"], "ProtocolVer": p["protocolVer"],
            "ExtendDataBytes": (len(p["extendData"]) if p["extendData"] is not None else None),
            "ExtendDataSha256": (sha(p["extendData"]) if p["extendData"] is not None else None)}


def info_report(info):
    params = info["parameters"]
    return {"Id": info["id"], "Relative": info["relative"], "Provider": provider_report(info["provider"]),
            "EncryptScope": info["scope"],
            "ParameterCount": (len(params) if params is not None else None),
            "Parameters": ([{"Name": n, "Type": t, "Value": norm_value(v)} for n, t, v in params]
                           if params is not None else None),
            "EncryptDate": info["encryptDate"], "DecryptSeedLoc": info["seedLoc"], "EntriesMapLoc": info["mapLoc"]}


def build_report(infos, canonical):
    return {"Kind": "EncryptionsBuild", "Standard": STANDARD, "EncryptInfoCount": len(infos), "MaxId": max_id(infos),
            "Xml": canonical.decode("utf-8"), "XmlBytes": len(canonical), "XmlSha256": sha(canonical),
            "RoundTripMatches": True, "CryptographicStatus": "STRUCTURE_ONLY", "Scope": SCOPE}


def inspect_report(infos, raw, canonical):
    return {"Kind": "Encryptions", "Standard": STANDARD, "EncryptInfoCount": len(infos), "MaxId": max_id(infos),
            "EncryptInfos": [info_report(i) for i in infos],
            "InputBytes": len(raw), "InputSha256": sha(raw),
            "CanonicalBytes": len(canonical), "CanonicalSha256": sha(canonical),
            "RoundTripMatches": raw == canonical, "CryptographicStatus": "STRUCTURE_ONLY", "Scope": SCOPE}


def independent_parse_check(path, infos):
    root = ET.parse(path).getroot()
    assert root.tag == Q + "Encryptions", root.tag
    eis = root.findall(Q + "EncryptInfo")
    assert len(eis) == len(infos)
    for ei, info in zip(eis, infos):
        assert ei.get("ID") == info["id"]
        assert ei.get("Relative") == info["relative"]
        prov = ei.find(Q + "Provider")
        assert prov is not None
        p = info["provider"]
        assert prov.get("Name") == p["name"]
        assert prov.get("Company") == p["company"]
        assert prov.get("Version") == p["version"]
        assert prov.get("ProtocolVer") == p["protocolVer"]
        ed = prov.find(Q + "ExtendData")
        assert (base64.b64decode(ed.text) if ed is not None else None) == p["extendData"]
        assert ei.find(Q + "EncryptScope").text.strip() == info["scope"]
        params_el = ei.find(Q + "Parameters")
        params = info["parameters"]
        if params is None:
            assert params_el is None
        else:
            assert params_el is not None
            ps = params_el.findall(Q + "Parameter")
            assert len(ps) == len(params)
            for pe, (n, t, v) in zip(ps, params):
                assert pe.get("Name") == n
                assert pe.get("Type") == t
                text = (pe.text or "").strip()
                assert (text if text else None) == norm_value(v)
        date_el = ei.find(Q + "EncryptDate")
        assert (date_el.text.strip() if date_el is not None else None) == info["encryptDate"]
        assert ei.find(Q + "DecryptSeedLoc").text.strip() == info["seedLoc"]
        assert ei.find(Q + "EntriesMapLoc").text.strip() == info["mapLoc"]


def emit_samples(repo):
    out = repo / "samples/documents/ofd-encryptions"
    out.mkdir(parents=True, exist_ok=True)
    single = canonical_xml([INFO1])
    chained = canonical_xml([INFO1, INFO2])
    (out / "single-encryptions.xml").write_bytes(single)
    (out / "chained-encryptions.xml").write_bytes(chained)
    model = {
        "Kind": "OfdEncryptionsKnownAnswer",
        "Standard": STANDARD,
        "Note": ("Synthetic OFD Encryptions.xml decryption-entry descriptor fixtures (GM/T 0099-2020 附录 C.3). "
                 "Each .xml is the canonical compact UTF-8 (no BOM) XML the published build-encryptions CLI must "
                 "reproduce byte-for-byte, independently hand-built here from the spec/components. Single is one "
                 "encryption operation (ofdrw-crypto, scope All); Chained adds a second operation with Relative=1, "
                 "a UTF-8 provider name, ProtocolVer, an opaque Base64 ExtendData blob and Parameters "
                 "(algorithm/名字/empty). DecryptSeedLoc/EntriesMapLoc/ID are opaque container references to "
                 "decryptseed.dat (increment 299) / entriesmap.dat (increment 301); this structure layer performs "
                 "NO crypto, resolves NO path, reads NO real key/certificate/document, and is NOT the OFD "
                 "encryption container orchestration (OFDEncryptor/OFDDecryptor) or package integration."),
        "Single": {"EncryptInfoCount": 1, "MaxId": max_id([INFO1]), "Xml": single.decode("utf-8"),
                   "XmlBytes": len(single), "XmlSha256": sha(single)},
        "Chained": {"EncryptInfoCount": 2, "MaxId": max_id([INFO1, INFO2]), "Xml": chained.decode("utf-8"),
                    "XmlBytes": len(chained), "XmlSha256": sha(chained)},
        "CryptographicStatus": "STRUCTURE_ONLY",
    }
    (out / "ofd-encryptions-kat.json").write_text(json.dumps(model, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    (out / "README.md").write_text(README, encoding="utf-8")
    print("emitted samples to", out)
    print("single-encryptions.xml", len(single), sha(single))
    print("chained-encryptions.xml", len(chained), sha(chained))


README = """# OFD Encryptions.xml 解密入口文件结构样例（合成）

本目录是**有界 OFD Encryptions.xml 解密入口描述符结构层**（GM/T 0099-2020 附录 C.3）的合成夹具，
对应 `Ofdrw.Tool.OfdEncryptions` 与 CLI `inspect-encryptions` / `build-encryptions`。

- `single-encryptions.xml`：单次加密操作，`EncryptInfo ID="1"`，`Provider Name="ofdrw-crypto"`
  （`Company="ofdrw.org"`、`Version="2.5.0"`），`EncryptScope="All"`，`EncryptDate="2021-07-13T18:10:12"`，
  `DecryptSeedLoc="decryptseed.dat"`、`EntriesMapLoc="entriesmap.dat"`，无 `Parameters`/`Relative`。
- `chained-encryptions.xml`：在 single 之上追加第二次操作 `EncryptInfo ID="2" Relative="1"`，
  UTF-8 提供者名 `合成-加密器`、`ProtocolVer="2.0"`、不透明 Base64 `ExtendData`（`0102030405`）、
  三个 `Parameter`（`algorithm=SM4-CBC`、`名字=值-éñ`、空值 `empty`），`MaxId=2`。
- `ofd-encryptions-kat.json`：两个夹具的规范 XML、字节数、SHA-256、`EncryptInfoCount`/`MaxId`。

`DecryptSeedLoc`/`EntriesMapLoc`/`ID` 是**不透明容器引用**（指向增量 299 `decryptseed.dat` /
增量 301 `entriesmap.dat`），本结构层**不解析任何路径、不做任何密码学**；`Provider`/`Parameters`/`ExtendData`
是**不透明扩展元数据**，不读取任何真实密钥/证书/文档，无网络。

规范序列化约定（`OfdXml.Serialize`）：紧凑、UTF-8 无 BOM、双引号声明、`ofd` 前缀、根 `xmlns:ofd`、
子元素 `EncryptInfo[]`；`EncryptInfo` 属性顺序 `ID`/`Relative?`，子元素顺序
`Provider`/`EncryptScope`/`Parameters?`/`EncryptDate?`/`DecryptSeedLoc`/`EntriesMapLoc`;
`Provider` 属性顺序 `Name`/`Company?`/`Version?`/`ProtocolVer?` 后接可选 `ExtendData`；
空元素自闭合（`<ofd:Parameters />`、`<ofd:Parameter Name="…" />`）、无尾随换行。
`ToXml(Parse(规范样例))` 与样例逐字节相等；非规范输入（属性/子元素乱序、异前缀、空白填充）被归一化到该规范形式。

复现：`python scripts/acceptance_ofd_encryptions.py --emit-samples`（写出本目录），
或 `--published <dir> --work-dir <new> --dotnet-root <sdk>` 对发布 CLI 做独立逐字节核验。
**这不是** OFD 文档加密容器编排（`OFDEncryptor`/`OFDDecryptor`）、`entriesmap.dat` 内容、包集成、
内容加解密或完整性保护——那些是后续增量。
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
    samples = repo / "samples/documents/ofd-encryptions"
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

    def build_check(label, infos):
        canonical = canonical_xml(infos)
        spec = work / (label + ".json")
        out = work / (label + ".xml")
        write_spec(spec, infos)
        cli = json.loads(run([executable, "build-encryptions", spec, out]).stdout)
        assert out.read_bytes() == canonical, f"{label}: CLI canonical bytes differ from independent hand-build"
        expected = build_report(infos, canonical)
        equal(label + " report", {k: v for k, v in cli.items() if k != "OutputFile"}, expected)
        assert cli["OutputFile"] and Path(cli["OutputFile"]).read_bytes() == canonical
        icli = json.loads(run([executable, "inspect-encryptions", out]).stdout)
        equal(label + " inspect", icli, inspect_report(infos, canonical, canonical))
        return canonical

    try:
        single = canonical_xml([INFO1])
        chained = canonical_xml([INFO1, INFO2])

        # 1) build-encryptions on both KAT descriptors: independent hand-built bytes + exact report equality.
        build_check("kat-single", [INFO1])
        build_check("kat-chained", [INFO1, INFO2])

        # 2) committed samples must equal the independent hand-build byte-for-byte.
        assert (samples / "single-encryptions.xml").read_bytes() == single, "committed single-encryptions.xml differs"
        assert (samples / "chained-encryptions.xml").read_bytes() == chained, "committed chained-encryptions.xml differs"

        # 3) inspect committed samples: exact report equality (RoundTripMatches true).
        cli = json.loads(run([executable, "inspect-encryptions", samples / "single-encryptions.xml"]).stdout)
        equal("inspect committed single", cli, inspect_report([INFO1], single, single))
        cli = json.loads(run([executable, "inspect-encryptions", samples / "chained-encryptions.xml"]).stdout)
        equal("inspect committed chained", cli, inspect_report([INFO1, INFO2], chained, chained))

        # 4) independently re-parse the committed samples with xml.etree (structure + Base64 payloads).
        independent_parse_check(samples / "single-encryptions.xml", [INFO1])
        independent_parse_check(samples / "chained-encryptions.xml", [INFO1, INFO2])

        # 5) committed kat.json must equal the independent computation.
        committed = json.loads((samples / "ofd-encryptions-kat.json").read_text(encoding="utf-8"))
        assert committed["Kind"] == "OfdEncryptionsKnownAnswer" and committed["CryptographicStatus"] == "STRUCTURE_ONLY"
        cs = committed["Single"]
        assert cs["Xml"].encode("utf-8") == single and cs["XmlSha256"] == sha(single) and cs["MaxId"] == 1
        cc = committed["Chained"]
        assert cc["Xml"].encode("utf-8") == chained and cc["XmlSha256"] == sha(chained) and cc["MaxId"] == 2

        # 6) second independent fixtures: UTF-8 provider name, absent optional fields, empty Parameters,
        #    padded parameter value, numeric/non-numeric IDs for MaxId, ExtendData on a different operation.
        info_a = {"id": "42", "relative": None,
                  "provider": {"name": "提供者-éñ", "company": None, "version": None, "protocolVer": None, "extendData": bytes(range(8))},
                  "scope": "Part", "parameters": [], "encryptDate": None, "seedLoc": "a.dat", "mapLoc": "b.dat"}
        info_b_raw = {"id": "7", "relative": "42",
                      "provider": {"name": "p2", "company": "c2", "version": "v2", "protocolVer": "pv2", "extendData": None},
                      "scope": "All",
                      "parameters": [("名字", None, "值-éñ"), ("flag", "string", None), ("padded", None, "  trim-me  ")],
                      "encryptDate": "2020-12-31T23:59:59", "seedLoc": "c.dat", "mapLoc": "d.dat"}
        info_b = dict(info_b_raw, parameters=[("名字", None, "值-éñ"), ("flag", "string", None), ("padded", None, "trim-me")])
        canonical2 = canonical_xml([info_a, info_b])
        spec2 = work / "fixture2.json"
        out2 = work / "fixture2.xml"
        write_spec(spec2, [info_a, info_b_raw])
        cli = json.loads(run([executable, "build-encryptions", spec2, out2]).stdout)
        assert out2.read_bytes() == canonical2, "fixture2 canonical bytes differ (UTF-8/absent/empty-params/trim normalization)"
        equal("fixture2 report", {k: v for k, v in cli.items() if k != "OutputFile"}, build_report([info_a, info_b], canonical2))
        independent_parse_check(out2, [info_a, info_b])
        assert cli["MaxId"] == 42

        # 7) non-canonical input (reordered attrs/children, foreign prefix, padded scope/value, pretty
        #    whitespace) must parse and normalize to the same canonical bytes; RoundTripMatches false on raw.
        reordered = ("<?xml version='1.0' encoding='utf-8'?><ns0:Encryptions xmlns:ns0=\"" + NS + "\">"
                     "<ns0:EncryptInfo ID=\"1\"><ns0:EntriesMapLoc>entriesmap.dat</ns0:EntriesMapLoc>"
                     "<ns0:DecryptSeedLoc>decryptseed.dat</ns0:DecryptSeedLoc><ns0:EncryptDate>2021-07-13T18:10:12</ns0:EncryptDate>"
                     "<ns0:EncryptScope>  All  </ns0:EncryptScope>"
                     "<ns0:Provider Version=\"2.5.0\" Company=\"ofdrw.org\" Name=\"ofdrw-crypto\" /></ns0:EncryptInfo></ns0:Encryptions>")
        rc = work / "reordered.xml"
        rc.write_bytes(reordered.encode("utf-8"))
        cli = json.loads(run([executable, "inspect-encryptions", rc]).stdout)
        assert cli["RoundTripMatches"] is False and cli["CanonicalSha256"] == sha(single)
        assert cli["EncryptInfos"][0]["EncryptScope"] == "All"
        pretty = (DECL + "\n<ofd:Encryptions xmlns:ofd=\"" + NS + "\">\n  <ofd:EncryptInfo ID=\"1\">\n    "
                  "<ofd:Provider Name=\"ofdrw-crypto\" Company=\"ofdrw.org\" Version=\"2.5.0\" />\n    "
                  "<ofd:EncryptScope>All</ofd:EncryptScope>\n    <ofd:EncryptDate>2021-07-13T18:10:12</ofd:EncryptDate>\n    "
                  "<ofd:DecryptSeedLoc>decryptseed.dat</ofd:DecryptSeedLoc>\n    <ofd:EntriesMapLoc>entriesmap.dat</ofd:EntriesMapLoc>\n  "
                  "</ofd:EncryptInfo>\n</ofd:Encryptions>")
        pp = work / "pretty.xml"
        pp.write_bytes(pretty.encode("utf-8"))
        cli = json.loads(run([executable, "inspect-encryptions", pp]).stdout)
        assert cli["RoundTripMatches"] is False and cli["CanonicalSha256"] == sha(single)

        # 8) refusal probes (all exit 1).
        def bad_xml(name, text):
            p = work / (name + ".xml")
            p.write_text(text, encoding="utf-8")
            run([executable, "inspect-encryptions", p], expected=1)

        def info_xml(provider='<ofd:Provider Name="p" />', scope='<ofd:EncryptScope>All</ofd:EncryptScope>',
                     seed='<ofd:DecryptSeedLoc>s.dat</ofd:DecryptSeedLoc>', map='<ofd:EntriesMapLoc>m.dat</ofd:EntriesMapLoc>',
                     extra='', attrs='ID="1"'):
            return '<ofd:EncryptInfo ' + attrs + '>' + provider + scope + extra + seed + map + '</ofd:EncryptInfo>'

        def enc(inner):
            return DECL + '<ofd:Encryptions xmlns:ofd="' + NS + '">' + inner + '</ofd:Encryptions>'

        bad_xml("r-notxml", "not xml at all")
        bad_xml("r-wrongroot", DECL + '<ofd:Wrong xmlns:ofd="' + NS + '" />')
        bad_xml("r-missing-id", enc(info_xml(attrs='')))
        bad_xml("r-empty-id", enc(info_xml(attrs='ID=""')))
        bad_xml("r-no-provider", enc(info_xml(provider='')))
        bad_xml("r-no-scope", enc(info_xml(scope='')))
        bad_xml("r-no-seed", enc(info_xml(seed='')))
        bad_xml("r-no-map", enc(info_xml(map='')))
        bad_xml("r-empty-scope", enc(info_xml(scope='<ofd:EncryptScope>  </ofd:EncryptScope>')))
        bad_xml("r-dup-provider", enc(info_xml(provider='<ofd:Provider Name="p" /><ofd:Provider Name="p" />')))
        bad_xml("r-dup-scope", enc(info_xml(scope='<ofd:EncryptScope>All</ofd:EncryptScope><ofd:EncryptScope>All</ofd:EncryptScope>')))
        bad_xml("r-unknown-attr", enc(info_xml(attrs='ID="1" Bogus="x"')))
        bad_xml("r-unknown-child", enc(info_xml() + '<ofd:Bogus />'))
        bad_xml("r-mixed-text", enc('<ofd:EncryptInfo ID="1">stray<ofd:Provider Name="p" /><ofd:EncryptScope>All</ofd:EncryptScope><ofd:DecryptSeedLoc>s.dat</ofd:DecryptSeedLoc><ofd:EntriesMapLoc>m.dat</ofd:EntriesMapLoc></ofd:EncryptInfo>'))
        bad_xml("r-provider-no-name", enc(info_xml(provider='<ofd:Provider />')))
        bad_xml("r-provider-empty-name", enc(info_xml(provider='<ofd:Provider Name="" />')))
        bad_xml("r-provider-unknown-attr", enc(info_xml(provider='<ofd:Provider Name="p" Bogus="x" />')))
        bad_xml("r-extend-b64-ws", enc(info_xml(provider='<ofd:Provider Name="p"><ofd:ExtendData> ' + b64(EXTEND) + '</ofd:ExtendData></ofd:Provider>')))
        bad_xml("r-extend-b64-charset", enc(info_xml(provider='<ofd:Provider Name="p"><ofd:ExtendData>####</ofd:ExtendData></ofd:Provider>')))
        bad_xml("r-date-tz", enc(info_xml(extra='<ofd:EncryptDate>2021-07-13T18:10:12Z</ofd:EncryptDate>')))
        bad_xml("r-date-month", enc(info_xml(extra='<ofd:EncryptDate>2021-7-13T18:10:12</ofd:EncryptDate>')))
        bad_xml("r-param-no-name", enc(info_xml(extra='<ofd:Parameters><ofd:Parameter /></ofd:Parameters>')))
        bad_xml("r-dup-parameters", enc(info_xml(extra='<ofd:Parameters /><ofd:Parameters />')))
        bad_xml("r-dtd", DECL + '<!DOCTYPE x [<!ENTITY a SYSTEM "file:///never-read">]><ofd:Encryptions xmlns:ofd="' + NS + '">&a;</ofd:Encryptions>')

        # build-side spec refusals.
        def bad_spec(name, spec):
            p = work / (name + ".json")
            p.write_text(json.dumps(spec, ensure_ascii=False), encoding="utf-8")
            run([executable, "build-encryptions", p], expected=1)

        base = {"id": "1", "provider": {"name": "p"}, "encryptScope": "All", "decryptSeedLoc": "s.dat", "entriesMapLoc": "m.dat"}
        bad_spec("b-missing-id", {"encryptInfos": [{k: v for k, v in base.items() if k != "id"}]})
        bad_spec("b-no-provider-name", {"encryptInfos": [dict(base, provider={})]})
        bad_spec("b-no-scope", {"encryptInfos": [{k: v for k, v in base.items() if k != "encryptScope"}]})
        bad_spec("b-no-seed", {"encryptInfos": [{k: v for k, v in base.items() if k != "decryptSeedLoc"}]})
        bad_spec("b-no-map", {"encryptInfos": [{k: v for k, v in base.items() if k != "entriesMapLoc"}]})
        bad_spec("b-bad-hex", {"encryptInfos": [dict(base, provider={"name": "p", "extendDataHex": "zz"})]})
        bad_spec("b-param-no-name", {"encryptInfos": [dict(base, parameters=[{}])]})
        # CLI argument-count refusals.
        run([executable, "inspect-encryptions"], expected=1)
        run([executable, "build-encryptions"], expected=1)

        report["independent"] = {"singleSha256": sha(single), "singleBytes": len(single),
                                 "chainedSha256": sha(chained), "chainedBytes": len(chained),
                                 "fixture2Sha256": sha(canonical2), "chainedMaxId": max_id([INFO1, INFO2]),
                                 "fixture2MaxId": max_id([info_a, info_b]), "extendDataHex": EXTEND.hex()}
        report["passed"] = True
    except Exception as error:  # noqa: BLE001
        report["failure"] = f"{type(error).__name__}: {error}"
    finally:
        (work / "ofd-encryptions-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(f"OFD encryptions acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'ofd-encryptions-acceptance.json'}")
        if not report.get("passed"):
            sys.exit(1)


if __name__ == "__main__":
    main()