#!/usr/bin/env python3
"""Independent acceptance for the bounded OFD decryptseed.dat key-description XML structure
(GM/T 0099-2020 附录 C.2). This is a STRUCTURE-ONLY increment: it independently hand-builds the canonical
decryptseed.dat XML byte-for-byte from the documented OfdXml serialization convention and the increment-298
FEK known-answer carrier bytes, requires the published build-decrypt-seed CLI output (and the committed
samples) to equal those bytes exactly, independently re-parses the committed samples with xml.etree to
confirm every attribute/child/Base64 payload, checks round-trip byte-stability and non-canonical
normalization, and probes ~22 malformed/oversized inputs that must refuse with exit 1. No product code is
reused; no crypto is performed here (the carried EncryptedWK/IV/UserCert bytes are the opaque 298 KAT
carriers, whose unwrap to the FEK is independently proven by acceptance_ofd_fek_wrap.py and the 299 unit
tests). No OFD document is encrypted, no real key/certificate is read, no network access."""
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
STANDARD = "GM/T 0099-2020 附录 C.2 (decryptseed.dat 密钥描述文件)"
SCOPE = ("Bounded OFD decryptseed.dat key-description XML structure (GM/T 0099-2020 附录 C.2): "
         "DecyptSeed/UserInfo/ExtendParams/Parameter read+write and a carrier bridge to the increment-298 FEK "
         "primitive; NOT crypto, NOT the OFD encryption container (EncryptInfo/Encryptions/entriesmap.dat/"
         "OFDEncryptor/OFDDecryptor), NOT package integration, content decryption or integrity protection. "
         "Synthetic carriers only; no real keys or certificates are read.")

# Opaque carrier payloads reuse the increment-298 FEK known-answer constants (synthetic only).
PW_FEK = bytes.fromhex("000102030405060708090a0b0c0d0e0f")
PW_IV = bytes.fromhex("101112131415161718191a1b1c1d1e1f")
PW_WK = bytes.fromhex("23db9e8005e2bce6793aed9ecce00639bbcad524f7f1231c0aa026aa35ac4167")
CERT_FEK = bytes.fromhex("0f0e0d0c0b0a09080706050403020100")
CERT_IV = bytes.fromhex("1f1e1d1c1b1a19181716151413121110")
CERT_WK = bytes.fromhex("3079022011c88ae04cec1ba554d03d5b5970333a83585826c2a985de5520d9e934389efb02210084b52d344fb21aa8ea38a4940c8332692b8d4da2393549212eafdc0f11ca5c9c"
                        "0420465b75dddd985c2e8948c7b46fdc9bca78126179f3eabd0bfb5ac032570710680410bd0b46c748314a04f1121ecb2f9af717")
CERT_BLOB = bytes.fromhex("3020020101041b73796e7468657469632d6f66642d66656b2d757365722d63657274")

PW_USER = {"userName": "alice", "userType": "Owner", "iv": PW_IV, "wk": PW_WK, "cert": None}
CERT_USER = {"userName": "bob", "userType": None, "iv": CERT_IV, "wk": CERT_WK, "cert": CERT_BLOB}
PW_PARAMS = []
CERT_PARAMS = [("algorithm", "SM4-CBC"), ("empty", None)]


def sha(data):
    return hashlib.sha256(data).hexdigest()


def b64(data):
    return base64.b64encode(data).decode("ascii")


def esc_attr(s):
    return s.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;").replace('"', "&quot;")


def esc_text(s):
    return s.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;").replace("\r", "&#13;")


def canonical_xml(seed_id, case_id, users, params):
    """Independently hand-build the canonical decryptseed.dat bytes per the documented OfdXml convention:
    double-quote declaration, ofd prefix, root attributes ID/EncryptCaseId then xmlns:ofd, UserInfo[] then
    ExtendParams, UserInfo attributes UserName/UserType then children IVValue?/EncryptedWK/UserCert?,
    Parameter attribute Name then trimmed text Value (empty/absent -> self-closing), compact, no trailing
    newline. This is derived from the spec/components, NOT from the C# implementation."""
    parts = [DECL, '<ofd:DecyptSeed ID="%s" EncryptCaseId="%s" xmlns:ofd="%s">' % (esc_attr(seed_id), esc_attr(case_id), NS)]
    for u in users:
        attrs = ""
        if u.get("userName") is not None:
            attrs += ' UserName="%s"' % esc_attr(u["userName"])
        if u.get("userType") is not None:
            attrs += ' UserType="%s"' % esc_attr(u["userType"])
        parts.append("<ofd:UserInfo%s>" % attrs)
        if u.get("iv") is not None:
            parts.append("<ofd:IVValue>%s</ofd:IVValue>" % b64(u["iv"]))
        parts.append("<ofd:EncryptedWK>%s</ofd:EncryptedWK>" % b64(u["wk"]))
        if u.get("cert") is not None:
            parts.append("<ofd:UserCert>%s</ofd:UserCert>" % b64(u["cert"]))
        parts.append("</ofd:UserInfo>")
    if not params:
        parts.append("<ofd:ExtendParams />")
    else:
        parts.append("<ofd:ExtendParams>")
        for name, value in params:
            v = value.strip() if value is not None else None
            if v:
                parts.append('<ofd:Parameter Name="%s">%s</ofd:Parameter>' % (esc_attr(name), esc_text(v)))
            else:
                parts.append('<ofd:Parameter Name="%s" />' % esc_attr(name))
        parts.append("</ofd:ExtendParams>")
    parts.append("</ofd:DecyptSeed>")
    return "".join(parts).encode("utf-8")


def write_spec(path, seed_id, case_id, users, params):
    spec = {"id": seed_id, "encryptCaseId": case_id,
            "userInfos": [{"userName": u.get("userName"), "userType": u.get("userType"),
                           "ivHex": (u["iv"].hex() if u.get("iv") is not None else None),
                           "encryptedWkHex": u["wk"].hex(),
                           "userCertHex": (u["cert"].hex() if u.get("cert") is not None else None)} for u in users],
            "extendParams": [{"name": n, "value": v} for n, v in params]}
    path.write_text(json.dumps(spec, ensure_ascii=False), encoding="utf-8")


def build_report(seed_id, case_id, users, params, canonical):
    return {"Kind": "DecryptSeedBuild", "Standard": STANDARD, "Id": seed_id, "EncryptCaseId": case_id,
            "UserInfoCount": len(users), "ExtendParamCount": len(params),
            "Xml": canonical.decode("utf-8"), "XmlBytes": len(canonical), "XmlSha256": sha(canonical),
            "RoundTripMatches": True, "CryptographicStatus": "STRUCTURE_ONLY", "Scope": SCOPE}


def inspect_report(seed_id, case_id, users, params, raw, canonical):
    return {"Kind": "DecryptSeed", "Standard": STANDARD, "Id": seed_id, "EncryptCaseId": case_id,
            "UserInfoCount": len(users),
            "UserInfos": [{"UserName": u.get("userName"), "UserType": u.get("userType"),
                           "EncryptedWkBytes": len(u["wk"]), "EncryptedWkSha256": sha(u["wk"]),
                           "IvBytes": (len(u["iv"]) if u.get("iv") is not None else None),
                           "IvHex": (u["iv"].hex() if u.get("iv") is not None else None),
                           "UserCertBytes": (len(u["cert"]) if u.get("cert") is not None else None),
                           "UserCertSha256": (sha(u["cert"]) if u.get("cert") is not None else None)} for u in users],
            "ExtendParamCount": len(params), "ExtendParams": [{"Name": n, "Value": v} for n, v in params],
            "InputBytes": len(raw), "InputSha256": sha(raw),
            "CanonicalBytes": len(canonical), "CanonicalSha256": sha(canonical),
            "RoundTripMatches": raw == canonical, "CryptographicStatus": "STRUCTURE_ONLY", "Scope": SCOPE}


def independent_parse_check(path, seed_id, case_id, users, params):
    root = ET.parse(path).getroot()
    assert root.tag == Q + "DecyptSeed", root.tag
    assert root.get("ID") == seed_id and root.get("EncryptCaseId") == case_id
    uis = root.findall(Q + "UserInfo")
    assert len(uis) == len(users)
    for ui, u in zip(uis, users):
        assert ui.get("UserName") == u.get("userName")
        assert ui.get("UserType") == u.get("userType")
        assert base64.b64decode(ui.find(Q + "EncryptedWK").text) == u["wk"]
        iv_el = ui.find(Q + "IVValue")
        assert (base64.b64decode(iv_el.text) if iv_el is not None else None) == u.get("iv")
        cert_el = ui.find(Q + "UserCert")
        assert (base64.b64decode(cert_el.text) if cert_el is not None else None) == u.get("cert")
    ep = root.find(Q + "ExtendParams")
    assert ep is not None
    ps = ep.findall(Q + "Parameter")
    assert len(ps) == len(params)
    for p, (n, v) in zip(ps, params):
        assert p.get("Name") == n
        text = (p.text or "").strip()
        assert (text if text else None) == v


def emit_samples(repo):
    out = repo / "samples/documents/ofd-decrypt-seed"
    out.mkdir(parents=True, exist_ok=True)
    pw_canonical = canonical_xml("1", "1.1.1", [PW_USER], PW_PARAMS)
    cert_canonical = canonical_xml("2", "1.1.2", [CERT_USER], CERT_PARAMS)
    (out / "password-seed.dat").write_bytes(pw_canonical)
    (out / "cert-seed.dat").write_bytes(cert_canonical)
    model = {
        "Kind": "OfdDecryptSeedKnownAnswer",
        "Standard": STANDARD,
        "Note": ("Synthetic OFD decryptseed.dat key-description fixtures (GM/T 0099-2020 附录 C.2). Each .dat is "
                 "the canonical compact UTF-8 (no BOM) XML the published build-decrypt-seed CLI must reproduce "
                 "byte-for-byte; the EncryptedWK/IVValue/UserCert Base64 payloads are the opaque increment-298 FEK "
                 "known-answer carriers (password 1.1.1 SM4-CBC WK, certificate 1.1.2 SM2Cipher DER WK), independently "
                 "hand-built here from the spec/components. UnwrappedFek/UnwrappedIv record the FEK those carriers "
                 "unwrap to via the 298 primitive (proven by acceptance_ofd_fek_wrap.py and the 299 unit tests); this "
                 "structure layer performs NO crypto. userCert is a synthetic opaque placeholder, NOT a real certificate; "
                 "no real key, no OFD document encryption container, no entriesmap.dat/EncryptInfo."),
        "Password": {"Id": "1", "EncryptCaseId": "1.1.1", "UserName": "alice", "UserType": "Owner",
                     "Iv": PW_IV.hex(), "EncryptedWk": PW_WK.hex(), "EncryptedWkBytes": len(PW_WK), "UserCert": None,
                     "ExtendParams": [], "Xml": pw_canonical.decode("utf-8"), "XmlBytes": len(pw_canonical),
                     "XmlSha256": sha(pw_canonical), "UnwrappedFek": PW_FEK.hex(), "UnwrappedIv": PW_IV.hex()},
        "Certificate": {"Id": "2", "EncryptCaseId": "1.1.2", "UserName": "bob", "UserType": None,
                        "Iv": CERT_IV.hex(), "EncryptedWk": CERT_WK.hex(), "EncryptedWkBytes": len(CERT_WK),
                        "UserCert": CERT_BLOB.hex(), "UserCertBytes": len(CERT_BLOB),
                        "ExtendParams": [{"Name": n, "Value": v} for n, v in CERT_PARAMS],
                        "Xml": cert_canonical.decode("utf-8"), "XmlBytes": len(cert_canonical),
                        "XmlSha256": sha(cert_canonical), "UnwrappedFek": CERT_FEK.hex(), "UnwrappedIv": CERT_IV.hex()},
        "CryptographicStatus": "STRUCTURE_ONLY",
    }
    (out / "ofd-decrypt-seed-kat.json").write_text(json.dumps(model, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    (out / "README.md").write_text(README, encoding="utf-8")
    print("emitted samples to", out)
    print("password-seed.dat", len(pw_canonical), sha(pw_canonical))
    print("cert-seed.dat", len(cert_canonical), sha(cert_canonical))


README = """# OFD decryptseed.dat 密钥描述文件结构样例（合成）

本目录是**有界 OFD decryptseed.dat 密钥描述 XML 结构层**（GM/T 0099-2020 附录 C.2）的合成夹具，
对应 `Ofdrw.Tool.OfdDecryptSeed` 与 CLI `inspect-decrypt-seed` / `build-decrypt-seed`。

- `password-seed.dat`：口令保护案例 `1.1.1`，`ID="1"`，单用户 `alice`/`Owner`，空 `ExtendParams`。
- `cert-seed.dat`：证书保护案例 `1.1.2`，`ID="2"`，单用户 `bob`，含 `UserCert` 与两个 `Parameter`
  （`algorithm=SM4-CBC`、空值 `empty`）。
- `ofd-decrypt-seed-kat.json`：两个种子的规范 XML、字节数、SHA-256、十六进制载体载荷与桥接解包结果。

`EncryptedWK`/`IVValue`/`UserCert` 的 Base64 载荷是**增量 298 FEK 已知答案的不透明载体**
（口令 SM4-CBC WK、证书 SM2Cipher DER WK），由独立 Python 从规范/分量手工拼装；本结构层**不做任何密码学**。
`UnwrappedFek`/`UnwrappedIv` 记录这些载体经 298 原语解包得到的 FEK（由 `acceptance_ofd_fek_wrap.py`
与 299 单元测试独立证明）。`userCert` 是**合成不透明占位，非真实证书**；不读取任何真实密钥/证书，无网络。

规范序列化约定（`OfdXml.Serialize`）：紧凑、UTF-8 无 BOM、双引号声明、`ofd` 前缀、
根属性顺序 `ID`/`EncryptCaseId` 后接 `xmlns:ofd`、子元素 `UserInfo[]` 后接 `ExtendParams`、
`UserInfo` 子元素顺序 `IVValue?`/`EncryptedWK`/`UserCert?`、空元素自闭合（`<ofd:ExtendParams />`）、无尾随换行。
`ToXml(Parse(规范样例))` 与样例逐字节相等；非规范输入（属性/子元素乱序、异前缀、空白填充）被归一化到该规范形式。

复现：`python scripts/acceptance_ofd_decrypt_seed.py --emit-samples`（写出本目录），
或 `--published <dir> --work-dir <new> --dotnet-root <sdk>` 对发布 CLI 做独立逐字节核验。
**这不是** OFD 文档加密容器（`EncryptInfo`/`Encryptions`/`entriesmap.dat`/`OFDEncryptor`/`OFDDecryptor`）、
包集成、内容加解密或完整性保护——那些是后续增量。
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
    samples = repo / "samples/documents/ofd-decrypt-seed"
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

    def build_check(label, seed_id, case_id, users, params):
        canonical = canonical_xml(seed_id, case_id, users, params)
        spec = work / (label + ".json")
        out = work / (label + ".dat")
        write_spec(spec, seed_id, case_id, users, params)
        cli = json.loads(run([executable, "build-decrypt-seed", spec, out]).stdout)
        assert out.read_bytes() == canonical, f"{label}: CLI canonical bytes differ from independent hand-build"
        expected = build_report(seed_id, case_id, users, params, canonical)
        equal(label + " report", {k: v for k, v in cli.items() if k != "OutputFile"}, expected)
        assert cli["OutputFile"] and Path(cli["OutputFile"]).read_bytes() == canonical
        # inspect the freshly built file: round-trip must be byte-exact.
        icli = json.loads(run([executable, "inspect-decrypt-seed", out]).stdout)
        equal(label + " inspect", icli, inspect_report(seed_id, case_id, users, params, canonical, canonical))
        return canonical

    try:
        pw_canonical = canonical_xml("1", "1.1.1", [PW_USER], PW_PARAMS)
        cert_canonical = canonical_xml("2", "1.1.2", [CERT_USER], CERT_PARAMS)

        # 1) build-decrypt-seed on both KAT carriers: independent hand-built bytes + exact report equality.
        build_check("kat-password", "1", "1.1.1", [PW_USER], PW_PARAMS)
        build_check("kat-cert", "2", "1.1.2", [CERT_USER], CERT_PARAMS)

        # 2) committed samples must equal the independent hand-build byte-for-byte.
        assert (samples / "password-seed.dat").read_bytes() == pw_canonical, "committed password-seed.dat differs"
        assert (samples / "cert-seed.dat").read_bytes() == cert_canonical, "committed cert-seed.dat differs"

        # 3) inspect committed samples: exact report equality (RoundTripMatches true).
        cli = json.loads(run([executable, "inspect-decrypt-seed", samples / "password-seed.dat"]).stdout)
        equal("inspect committed password", cli, inspect_report("1", "1.1.1", [PW_USER], PW_PARAMS, pw_canonical, pw_canonical))
        cli = json.loads(run([executable, "inspect-decrypt-seed", samples / "cert-seed.dat"]).stdout)
        equal("inspect committed cert", cli, inspect_report("2", "1.1.2", [CERT_USER], CERT_PARAMS, cert_canonical, cert_canonical))

        # 4) independently re-parse the committed samples with xml.etree (structure + Base64 payloads).
        independent_parse_check(samples / "password-seed.dat", "1", "1.1.1", [PW_USER], PW_PARAMS)
        independent_parse_check(samples / "cert-seed.dat", "2", "1.1.2", [CERT_USER], CERT_PARAMS)

        # 5) committed kat.json must equal the independent computation.
        committed = json.loads((samples / "ofd-decrypt-seed-kat.json").read_text(encoding="utf-8"))
        assert committed["Kind"] == "OfdDecryptSeedKnownAnswer" and committed["CryptographicStatus"] == "STRUCTURE_ONLY"
        cp = committed["Password"]
        assert cp["Xml"].encode("utf-8") == pw_canonical and cp["XmlSha256"] == sha(pw_canonical)
        assert cp["EncryptedWk"] == PW_WK.hex() and cp["Iv"] == PW_IV.hex() and cp["UnwrappedFek"] == PW_FEK.hex()
        cc = committed["Certificate"]
        assert cc["Xml"].encode("utf-8") == cert_canonical and cc["XmlSha256"] == sha(cert_canonical)
        assert cc["EncryptedWk"] == CERT_WK.hex() and cc["UserCert"] == CERT_BLOB.hex() and cc["UnwrappedFek"] == CERT_FEK.hex()

        # 6) second independent fixtures: multiple users, UTF-8 names, absent IV/UserType, valued params.
        u_a = {"userName": "用户-éñ", "userType": "Owner", "iv": bytes(range(16)), "wk": bytes((i * 7 + 1) & 255 for i in range(32)), "cert": None}
        u_b = {"userName": None, "userType": None, "iv": None, "wk": bytes((i * 11 + 3) & 255 for i in range(32)), "cert": None}
        params2 = [("名字", "值-éñ"), ("flag", None), ("padded", "  trim-me  ")]
        norm_params2 = [("名字", "值-éñ"), ("flag", None), ("padded", "trim-me")]
        canonical2 = canonical_xml("42", "1.1.1", [u_a, u_b], norm_params2)
        spec2 = work / "fixture2.json"
        out2 = work / "fixture2.dat"
        write_spec(spec2, "42", "1.1.1", [u_a, u_b], params2)
        cli = json.loads(run([executable, "build-decrypt-seed", spec2, out2]).stdout)
        assert out2.read_bytes() == canonical2, "fixture2 canonical bytes differ (UTF-8/absent-IV/trim normalization)"
        equal("fixture2 report", {k: v for k, v in cli.items() if k != "OutputFile"}, build_report("42", "1.1.1", [u_a, u_b], norm_params2, canonical2))
        independent_parse_check(out2, "42", "1.1.1", [u_a, u_b], norm_params2)

        # 7) second certificate fixture with userType and a different opaque carrier.
        blob3 = bytes.fromhex("3020020102041b7365636f6e642d73796e7468657469632d63617272696572")
        u_c = {"userName": "dave", "userType": "User", "iv": bytes((i * 23 + 5) & 255 for i in range(16)), "wk": bytes((i * 17 + 9) & 255 for i in range(123)), "cert": blob3}
        build_check("fixture-cert", "7", "1.1.2", [u_c], [("k", "v")])

        # 8) non-canonical input (reordered attrs/children, foreign prefix, padded value, pretty whitespace)
        #    must parse and normalize to the same canonical bytes; RoundTripMatches false on the raw input.
        reordered = ("<?xml version='1.0' encoding='utf-8'?><ns0:DecyptSeed xmlns:ns0=\"" + NS + "\" EncryptCaseId=\"1.1.1\" ID=\"1\">"
                     "<ns0:ExtendParams><ns0:Parameter Name=\"algorithm\">  SM4-CBC  </ns0:Parameter></ns0:ExtendParams>"
                     "<ns0:UserInfo UserType=\"Owner\" UserName=\"alice\"><ns0:EncryptedWK>" + b64(PW_WK) + "</ns0:EncryptedWK>"
                     "<ns0:IVValue>" + b64(PW_IV) + "</ns0:IVValue></ns0:UserInfo></ns0:DecyptSeed>")
        norm_target = canonical_xml("1", "1.1.1", [PW_USER], [("algorithm", "SM4-CBC")])
        rc = work / "reordered.dat"
        rc.write_bytes(reordered.encode("utf-8"))
        cli = json.loads(run([executable, "inspect-decrypt-seed", rc]).stdout)
        assert cli["RoundTripMatches"] is False and cli["CanonicalSha256"] == sha(norm_target)
        assert cli["Id"] == "1" and cli["ExtendParams"] == [{"Name": "algorithm", "Value": "SM4-CBC"}]
        # rebuilding from the parsed structure yields the canonical target byte-for-byte.
        spec_n = work / "normalized.json"
        out_n = work / "normalized.dat"
        write_spec(spec_n, "1", "1.1.1", [PW_USER], [("algorithm", "SM4-CBC")])
        run([executable, "build-decrypt-seed", spec_n, out_n])
        assert out_n.read_bytes() == norm_target

        # 9) refusal probes (all exit 1).
        def bad_xml(name, text):
            p = work / (name + ".dat")
            p.write_text(text, encoding="utf-8")
            run([executable, "inspect-decrypt-seed", p], expected=1)

        def user_xml(wk=None, iv=None, cert=None, attrs='UserName="alice"', case="1.1.1"):
            wk = wk if wk is not None else b64(PW_WK)
            inner = ""
            if iv is not None:
                inner += "<ofd:IVValue>" + iv + "</ofd:IVValue>"
            inner += "<ofd:EncryptedWK>" + wk + "</ofd:EncryptedWK>"
            if cert is not None:
                inner += "<ofd:UserCert>" + cert + "</ofd:UserCert>"
            return "<ofd:UserInfo " + attrs + ">" + inner + "</ofd:UserInfo>"

        def seed(inner, attrs='ID="1" EncryptCaseId="1.1.1"'):
            return DECL + '<ofd:DecyptSeed ' + attrs + ' xmlns:ofd="' + NS + '">' + inner + "</ofd:DecyptSeed>"

        ep = "<ofd:ExtendParams />"
        bad_xml("r-notxml", "not xml at all")
        bad_xml("r-wrongroot", DECL + '<ofd:Wrong xmlns:ofd="' + NS + '" />')
        bad_xml("r-missing-id", seed(user_xml() + ep, 'EncryptCaseId="1.1.1"'))
        bad_xml("r-missing-case", seed(user_xml() + ep, 'ID="1"'))
        bad_xml("r-empty-id", seed(user_xml() + ep, 'ID="" EncryptCaseId="1.1.1"'))
        bad_xml("r-bad-case", seed(user_xml() + ep, 'ID="1" EncryptCaseId="1.1.3"'))
        bad_xml("r-no-user", seed(ep))
        bad_xml("r-no-extend", seed(user_xml()))
        bad_xml("r-no-wk", seed('<ofd:UserInfo UserName="a" />' + ep))
        bad_xml("r-dup-wk", seed("<ofd:UserInfo><ofd:EncryptedWK>" + b64(PW_WK) + "</ofd:EncryptedWK><ofd:EncryptedWK>" + b64(PW_WK) + "</ofd:EncryptedWK></ofd:UserInfo>" + ep))
        bad_xml("r-dup-extend", seed(user_xml() + ep + ep))
        bad_xml("r-unknown-attr", seed(user_xml(attrs='UserName="a" Bogus="x"') + ep))
        bad_xml("r-unknown-child", seed(user_xml() + ep + "<ofd:Bogus />"))
        bad_xml("r-mixed-text", seed('<ofd:UserInfo UserName="a">stray<ofd:EncryptedWK>' + b64(PW_WK) + "</ofd:EncryptedWK></ofd:UserInfo>" + ep))
        bad_xml("r-bad-usertype", seed(user_xml(attrs='UserName="a" UserType="Admin"') + ep))
        bad_xml("r-iv-size", seed(user_xml(iv=b64(bytes(15))) + ep))
        bad_xml("r-b64-ws", seed(user_xml(wk=" " + b64(PW_WK)) + ep))
        bad_xml("r-b64-charset", seed(user_xml(wk="####") + ep))
        bad_xml("r-cert-missing", seed(user_xml(wk=b64(CERT_WK), attrs='UserName="bob"') + ep, 'ID="2" EncryptCaseId="1.1.2"'))
        bad_xml("r-cert-on-password", seed(user_xml(cert=b64(CERT_BLOB)) + ep))
        bad_xml("r-dtd", DECL + '<!DOCTYPE x [<!ENTITY a SYSTEM "file:///never-read">]><ofd:DecyptSeed xmlns:ofd="' + NS + '" ID="1" EncryptCaseId="1.1.1">&a;</ofd:DecyptSeed>')
        # build-side spec refusals.
        def bad_spec(name, spec):
            p = work / (name + ".json")
            p.write_text(json.dumps(spec, ensure_ascii=False), encoding="utf-8")
            run([executable, "build-decrypt-seed", p], expected=1)

        bad_spec("b-missing-id", {"encryptCaseId": "1.1.1", "userInfos": [{"encryptedWkHex": PW_WK.hex()}]})
        bad_spec("b-no-users", {"id": "1", "encryptCaseId": "1.1.1", "userInfos": []})
        bad_spec("b-bad-hex", {"id": "1", "encryptCaseId": "1.1.1", "userInfos": [{"encryptedWkHex": "zz"}]})
        bad_spec("b-cert-missing", {"id": "2", "encryptCaseId": "1.1.2", "userInfos": [{"userName": "bob", "encryptedWkHex": CERT_WK.hex()}]})
        # CLI argument-count refusals.
        run([executable, "inspect-decrypt-seed"], expected=1)
        run([executable, "build-decrypt-seed"], expected=1)

        report["independent"] = {"passwordSeedSha256": sha(pw_canonical), "passwordSeedBytes": len(pw_canonical),
                                 "certSeedSha256": sha(cert_canonical), "certSeedBytes": len(cert_canonical),
                                 "fixture2Sha256": sha(canonical2), "normalizedSha256": sha(norm_target),
                                 "passwordEncryptedWk": PW_WK.hex(), "certEncryptedWk": CERT_WK.hex(),
                                 "certUserCert": CERT_BLOB.hex()}
        report["passed"] = True
    except Exception as error:  # noqa: BLE001
        report["failure"] = f"{type(error).__name__}: {error}"
    finally:
        (work / "ofd-decrypt-seed-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(f"OFD decryptseed acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'ofd-decrypt-seed-acceptance.json'}")
        if not report.get("passed"):
            sys.exit(1)


if __name__ == "__main__":
    main()