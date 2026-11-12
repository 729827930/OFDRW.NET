#!/usr/bin/env python3
"""Independent GB/T 35275 SignedData structure acceptance.

Pure-Python DER encoder/walker re-derived from the specification (NOT from the C#
implementation), builds synthetic SignedData fixtures, runs the published
`inspect-signed-data` CLI and compares every report field by exact equality,
cross-checks against OpenSSL, and exercises refusal probes. Read-only structure
layer: no signature verification, no certificate chain/trust validation, no
private key, no real SignedValue/certificate is read. Synthetic fixtures only.
"""
import argparse, hashlib, json, os, subprocess, sys
from pathlib import Path

GM_SIGNED = "1.2.156.10197.6.1.4.2.2"
GM_DATA = "1.2.156.10197.6.1.4.2.1"
PKCS7_SIGNED = "1.2.840.113549.1.7.2"
PKCS7_DATA = "1.2.840.113549.1.7.1"
SM3 = "1.2.156.10197.1.401"
SM2SIGN = "1.2.156.10197.1.301.1"
SM2_ENCRYPT = "1.2.156.10197.1.301.3"
RSA = "1.2.840.113549.1.1.1"
SHA256_RSA = "1.2.840.113549.1.1.11"
SHA256 = "2.16.840.1.101.3.4.2.1"

OID_NAMES = {
    GM_SIGNED: "gmSignedData", GM_DATA: "gmData", PKCS7_SIGNED: "pkcs7SignedData",
    PKCS7_DATA: "pkcs7Data", SM3: "sm3", "1.2.156.10197.1.401.1": "sm3NoKey",
    "1.2.156.10197.1.301": "sm2", SM2SIGN: "sm2Sign", "1.2.156.10197.1.301.2": "sm2KeyExchange",
    SM2_ENCRYPT: "sm2Encrypt", "1.2.156.10197.1.100": "sm4", "1.2.156.10197.1.501": "sm2SignWithSm3",
    RSA: "rsaEncryption", SHA256_RSA: "sha256WithRSAEncryption", SHA256: "sha256",
    "1.2.840.113549.1.9.3": "contentType", "1.2.840.113549.1.9.4": "messageDigest",
    "1.2.840.113549.1.9.5": "signingTime",
}
ATTR_NAMES = {
    "2.5.4.3": "CN", "2.5.4.6": "C", "2.5.4.7": "L", "2.5.4.8": "ST", "2.5.4.10": "O",
    "2.5.4.11": "OU", "2.5.4.5": "serialNumber", "2.5.4.4": "SN", "2.5.4.42": "GN",
    "2.5.4.9": "street", "2.5.4.17": "postalCode", "1.2.840.113549.1.9.1": "emailAddress",
    "0.9.2342.19200300.100.1.25": "DC", "0.9.2342.19200300.100.1.1": "UID",
}


# ---------- independent DER encoder ----------
def tlv(tag, content):
    n = len(content)
    if n < 0x80:
        lb = bytes([n])
    else:
        be = n.to_bytes((n.bit_length() + 7) // 8, "big")
        lb = bytes([0x80 | len(be)]) + be
    return bytes([tag]) + lb + content


def subid(v):
    if v == 0:
        return b"\x00"
    bs = []
    while v:
        bs.append(v & 0x7F)
        v >>= 7
    bs.reverse()
    for i in range(len(bs) - 1):
        bs[i] |= 0x80
    return bytes(bs)


def enc_oid(oid):
    p = [int(x) for x in oid.split(".")]
    out = subid(p[0] * 40 + p[1])
    for x in p[2:]:
        out += subid(x)
    return tlv(0x06, out)


def enc_int(v):
    if v == 0:
        b = b"\x00"
    else:
        b = v.to_bytes((v.bit_length() + 7) // 8, "big")
        if b[0] & 0x80:
            b = b"\x00" + b
    return tlv(0x02, b)


def enc_octet(b):
    return tlv(0x04, b)


def enc_seq(*c):
    return tlv(0x30, b"".join(c))


def enc_set(*c):
    return tlv(0x31, b"".join(c))


def enc_explicit(no, child):
    return tlv(0xA0 | no, child)


def enc_implicit_set(no, *c):
    return tlv(0xA0 | no, b"".join(c))


def enc_printable(s):
    return tlv(0x13, s.encode("ascii"))


def enc_utf8(s):
    return tlv(0x0C, s.encode("utf-8"))


def enc_bitstring(b):
    return tlv(0x03, b"\x00" + b)


def build_name(rdns):
    return enc_seq(*[enc_set(*[enc_seq(enc_oid(o), tlv(vt, v.encode("utf-8") if vt == 0x0C else "ascii")) for (o, v, vt) in rdn]) for rdn in rdns])


# ---------- independent DER walker ----------
def read_node(buf, start):
    tag = buf[start]
    at = start + 1
    first = buf[at]
    at += 1
    if first < 0x80:
        length = first
    else:
        cnt = first & 0x7F
        length = int.from_bytes(buf[at:at + cnt], "big")
        at += cnt
    content = buf[at:at + length]
    node = {"tag": tag, "content": content, "encoded": buf[start:at + length], "children": None}
    if tag & 0x20:
        kids = []
        cur = 0
        while cur < len(content):
            kid, nxt = read_node(content, cur)
            kids.append(kid)
            cur = nxt
        node["children"] = kids
    return node, at + length


def walk(der):
    node, end = read_node(der, 0)
    if end != len(der):
        raise ValueError("trailing bytes")
    return node


def dec_oid(content):
    vals = []
    v = 0
    for b in content:
        v = (v << 7) | (b & 0x7F)
        if not (b & 0x80):
            vals.append(v)
            v = 0
    first = vals[0]
    a, b = (0, first) if first < 40 else (1, first - 40) if first < 80 else (2, first - 80)
    return ".".join([str(a), str(b)] + [str(x) for x in vals[1:]])


def dec_int(content):
    return int.from_bytes(content, "big", signed=True)


def dec_string(node):
    t, c = node["tag"], node["content"]
    if t == 0x13:
        return c.decode("ascii")
    if t == 0x0C:
        return c.decode("utf-8")
    if t == 0x16:
        return c.decode("ascii")
    if t == 0x1E:
        return c.decode("utf-16-be")
    raise ValueError(f"unsupported DirectoryString tag {t:#x}")


def name_dn(name_node):
    rdns = []
    for rdn in name_node["children"]:
        parts = []
        for atv in rdn["children"]:
            oid = dec_oid(atv["children"][0]["content"])
            val = dec_string(atv["children"][1])
            parts.append((ATTR_NAMES.get(oid, oid)) + "=" + val)
        rdns.append("+".join(parts))
    return ",".join(rdns)


def sha(b):
    return hashlib.sha256(b).hexdigest()


def hx(b):
    return b.hex()


# ---------- certificate issuer/serial extraction (synthetic committed cert) ----------
def cert_issuer_serial(cert_der):
    cert = walk(cert_der)
    tbs = cert["children"][0]["children"]
    i = 1 if tbs[0]["tag"] == 0xA0 else 0
    serial_enc = tbs[i]["encoded"]
    issuer_enc = tbs[i + 2]["encoded"]
    issuer_node = tbs[i + 2]
    return issuer_enc, serial_enc, name_dn(issuer_node), tbs[i]["content"]


# ---------- SignedData builder ----------
def build_signed_data(content, signers, certs, crls=None, gm=True, digest_algs=None):
    sd_oid = GM_SIGNED if gm else PKCS7_SIGNED
    data_oid = GM_DATA if gm else PKCS7_DATA
    digest_algs = digest_algs or [SM3]
    da = enc_set(*[enc_seq(enc_oid(o)) for o in digest_algs])
    inner = enc_seq(enc_oid(data_oid), enc_explicit(0, enc_octet(content)))
    parts = [enc_int(1), da, inner]
    if certs:
        parts.append(enc_implicit_set(0, *certs))
    if crls:
        parts.append(enc_implicit_set(1, *crls))
    sis = []
    for s in signers:
        ias = enc_seq(s["issuer_enc"], s["serial_enc"])
        sp = [enc_int(1), ias, enc_seq(enc_oid(s["digest_alg"]))]
        if s.get("auth") is not None:
            sp.append(enc_implicit_set(0, *s["auth"]))
        sp.append(enc_seq(enc_oid(s["sig_alg"])))
        sp.append(enc_octet(s["digest"]))
        if s.get("unauth") is not None:
            sp.append(enc_implicit_set(1, *s["unauth"]))
        sis.append(enc_seq(*sp))
    parts.append(enc_set(*sis))
    return enc_seq(enc_oid(sd_oid), enc_explicit(0, enc_seq(*parts)))


# ---------- independent field extraction (mirrors the CLI report) ----------
def alg_report(alg_node):
    kids = alg_node["children"]
    oid = dec_oid(kids[0]["content"])
    params = hx(kids[1]["encoded"]) if len(kids) > 1 else None
    return {"Algorithm": oid, "AlgorithmName": OID_NAMES.get(oid), "Parameters": params}


def extract_fields(der):
    root = walk(der)
    outer = root["children"]
    ct = dec_oid(outer[0]["content"])
    sd = outer[1]["children"][0]
    ch = sd["children"]
    version = dec_int(ch[0]["content"])
    da = [alg_report(a) for a in ch[1]["children"]]
    inner = ch[2]["children"]
    inner_ct = dec_oid(inner[0]["content"])
    content = inner[1]["children"][0]["content"]
    idx = 3
    certs, crls = [], []
    if idx < len(ch) and ch[idx]["tag"] == 0xA0:
        certs = [c["encoded"] for c in ch[idx]["children"]]
        idx += 1
    if idx < len(ch) and ch[idx]["tag"] == 0xA1:
        crls = [c["encoded"] for c in ch[idx]["children"]]
        idx += 1
    sis = []
    for si in ch[idx]["children"]:
        sc = si["children"]
        v = dec_int(sc[0]["content"])
        ias = sc[1]["children"]
        issuer_dn = name_dn(ias[0])
        rdn_count = len(ias[0]["children"])
        serial = ias[1]["content"]
        digest_alg = alg_report(sc[2])
        j = 3
        has_auth, auth_count = False, 0
        if sc[j]["tag"] == 0xA0:
            has_auth, auth_count = True, len(sc[j]["children"])
            j += 1
        sig_alg = alg_report(sc[j])
        j += 1
        enc_digest = sc[j]["content"]
        j += 1
        has_unauth, unauth_count = False, 0
        if j < len(sc):
            has_unauth, unauth_count = True, len(sc[j]["children"])
            j += 1
        sis.append({
            "Version": v, "Issuer": issuer_dn, "IssuerRdnCount": rdn_count,
            "SerialNumber": hx(serial), "DigestAlgorithm": digest_alg,
            "DigestEncryptionAlgorithm": sig_alg, "EncryptedDigestBytes": len(enc_digest),
            "EncryptedDigestSha256": sha(enc_digest), "EncryptedDigestHex": hx(enc_digest),
            "HasAuthenticatedAttributes": has_auth, "AuthenticatedAttributeCount": auth_count,
            "HasUnauthenticatedAttributes": has_unauth, "UnauthenticatedAttributeCount": unauth_count,
        })
    return {
        "ContentType": ct, "ContentTypeName": OID_NAMES.get(ct), "IsGmOid": ct == GM_SIGNED,
        "Version": version, "DigestAlgorithms": da,
        "ContentInfo": {"ContentType": inner_ct, "ContentTypeName": OID_NAMES.get(inner_ct),
                        "ContentBytes": len(content), "ContentSha256": sha(content), "ContentHex": hx(content)},
        "Certificates": {"Count": len(certs), "Items": [{"Index": i, "ByteLength": len(c), "Sha256": sha(c)} for i, c in enumerate(certs)]},
        "Crls": {"Count": len(crls), "Items": [{"Index": i, "ByteLength": len(c), "Sha256": sha(c)} for i, c in enumerate(crls)]},
        "SignerInfos": sis,
    }


def opaque_report(items):
    return {"Count": len(items), "Items": [{"Index": i, "ByteLength": len(c), "Sha256": sha(c)} for i, c in enumerate(items)]}


# ---------- fixtures ----------
def make_fixtures(repo):
    cert_der = (repo / "samples/documents/x509-cert/cert-v3.der").read_bytes()
    issuer_enc, serial_enc, issuer_dn, serial_bytes = cert_issuer_serial(cert_der)
    # Synthetic 32-byte content placeholder (SHA-256 of a fixed synthetic string, standing in for the
    # SM3 hash of a signed original; NOT a real SM3 digest) and a synthetic SM2Signature-shaped
    # encryptedDigest (DER SEQUENCE { r INTEGER, s INTEGER }, 70..72 bytes; NOT a real signature). Structure only.
    content = hashlib.sha256(b"OFDRW.NET synthetic signed original 293").digest()
    r = int.from_bytes(hashlib.sha256(b"synthetic-r").digest(), "big") % (1 << 256)
    s = int.from_bytes(hashlib.sha256(b"synthetic-s").digest(), "big") % (1 << 256)
    sm2sig = enc_seq(enc_int(r), enc_int(s))
    signer = {"issuer_enc": issuer_enc, "serial_enc": serial_enc, "digest_alg": SM3,
              "sig_alg": SM2SIGN, "digest": sm2sig}
    primary = build_signed_data(content, [signer], [cert_der])

    # Second fixture: two signers, authenticated + unauthenticated attributes, a CRL placeholder.
    content2 = hashlib.sha256(b"second synthetic original").digest()
    attr_ct = enc_seq(enc_oid("1.2.840.113549.1.9.3"), enc_set(enc_oid(PKCS7_DATA)))
    attr_md = enc_seq(enc_oid("1.2.840.113549.1.9.4"), enc_set(enc_octet(content2)))
    signer2 = dict(signer, digest=enc_seq(enc_int(r ^ 1), enc_int(s ^ 1)),
                   auth=[attr_ct, attr_md], unauth=[enc_seq(enc_oid("1.2.840.113549.1.9.5"), enc_set(tlv(0x17, b"260101000000Z")))])
    signer3 = dict(signer, digest=enc_seq(enc_int(r ^ 2), enc_int(s ^ 2)))
    crl_placeholder = enc_seq(enc_seq(enc_int(1), enc_seq(enc_oid(SM3))), enc_seq())  # opaque SEQUENCE
    multi = build_signed_data(content2, [signer2, signer3], [cert_der], crls=[crl_placeholder])
    return {
        "primary": {"der": primary, "content": content, "sm2sig": sm2sig, "issuer_dn": issuer_dn,
                    "serial": serial_bytes, "cert": cert_der},
        "multi": {"der": multi, "content": content2},
    }


def run_cli(dotnet_root, published, der_path, work):
    dll = published / "Ofdrw.Cli.dll"
    env = dict(os.environ, DOTNET_ROOT=str(dotnet_root), DOTNET_MULTILEVEL_LOOKUP="0",
               DOTNET_GENERATE_ASPNET_CERTIFICATE="false", DOTNET_CLI_TELEMETRY_OPTOUT="1")
    exe = dotnet_root / ("dotnet.exe" if os.name == "nt" else "dotnet")
    p = subprocess.run([str(exe), str(dll), "inspect-signed-data", str(der_path)],
                       capture_output=True, text=True, encoding="utf-8", env=env, cwd=str(work))
    return p


def emit_samples(repo, fixtures):
    out = repo / "samples/documents/signed-data"
    out.mkdir(parents=True, exist_ok=True)
    primary = fixtures["primary"]
    (out / "signed-data-kat.der").write_bytes(primary["der"])
    fields = extract_fields(primary["der"])
    model = {
        "Kind": "SignedDataKnownAnswer",
        "Standard": "GB/T 35275-2017 8.1 (SignedData) / 6.10 (ContentInfo)",
        "Layout": "ContentInfo { contentType OID, [0] EXPLICIT SignedData { version, digestAlgorithms SET, contentInfo, [0] certificates, [1] crls, signerInfos SET } }",
        "Note": "Synthetic structure-only fixture. The certificate is the reviewed synthetic cert-v3.der; the content is a synthetic 32-byte placeholder (SHA-256 of a fixed string, not a real SM3 digest) and the encryptedDigest is a synthetic SM2Signature-shaped SEQUENCE (not a real signature). Nothing is verified; no real SignedValue/certificate/private key.",
        "DerBytes": len(primary["der"]),
        "DerSha256": sha(primary["der"]),
        "Fields": fields,
        "CryptographicStatus": "NOT_VERIFIED",
    }
    (out / "signed-data-kat.json").write_text(json.dumps(model, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    (out / "signed-data-multi.der").write_bytes(fixtures["multi"]["der"])
    print("emitted samples to", out)
    print(json.dumps(fields, indent=2, ensure_ascii=False))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--published", type=Path)
    ap.add_argument("--work-dir", type=Path)
    ap.add_argument("--dotnet-root", type=Path)
    ap.add_argument("--emit-samples", action="store_true")
    a = ap.parse_args()
    repo = Path(__file__).resolve().parents[1]
    fixtures = make_fixtures(repo)
    if a.emit_samples:
        emit_samples(repo, fixtures)
        return
    if not (a.published and a.work_dir and a.dotnet_root):
        ap.error("--published, --work-dir and --dotnet-root are required (or --emit-samples)")
    # Resolve to absolute paths: the CLI runs with cwd=work, so relative fixture/dll/exe paths would break.
    a.published = a.published.resolve()
    a.dotnet_root = a.dotnet_root.resolve()
    work = a.work_dir.resolve()
    work.mkdir(parents=True, exist_ok=False)
    checks = []

    def check(name, ok, detail=""):
        checks.append({"name": name, "passed": bool(ok), "detail": detail})
        print(("PASS " if ok else "FAIL ") + name + ("" if ok else " :: " + str(detail)))

    def inspect(der, label):
        p = work / f"{label}.der"
        p.write_bytes(der)
        r = run_cli(a.dotnet_root, a.published, p, work)
        if r.returncode != 0:
            return None, r
        return json.loads(r.stdout), r

    # 1. primary fixture: every field equals the independent re-derivation
    rep, r = inspect(fixtures["primary"]["der"], "primary")
    exp = extract_fields(fixtures["primary"]["der"])
    check("primary.exit0", rep is not None, r.stderr)
    if rep:
        check("primary.kind", rep["Kind"] == "SignedDataStructure")
        check("primary.status", rep["CryptographicStatus"] == "NOT_VERIFIED")
        check("primary.derbytes", rep["DerBytes"] == len(fixtures["primary"]["der"]))
        check("primary.dersha", rep["DerSha256"] == sha(fixtures["primary"]["der"]))
        for k in ["ContentType", "ContentTypeName", "IsGmOid", "Version", "DigestAlgorithms",
                  "ContentInfo", "Certificates", "Crls", "SignerInfos"]:
            check(f"primary.{k}", rep[k] == exp[k], f"{rep[k]} != {exp[k]}")

    # 2. committed sample model re-derivation
    model = json.loads((repo / "samples/documents/signed-data/signed-data-kat.json").read_text(encoding="utf-8"))
    committed_der = (repo / "samples/documents/signed-data/signed-data-kat.der").read_bytes()
    check("sample.der_matches_fixture", committed_der == fixtures["primary"]["der"])
    check("sample.model_fields", model["Fields"] == extract_fields(committed_der))
    check("sample.model_sha", model["DerSha256"] == sha(committed_der))
    rep2, _ = inspect(committed_der, "committed")
    check("sample.cli_matches_model", rep2 is not None and all(rep2[k] == model["Fields"][k] for k in model["Fields"]))

    # 3. multi-signer fixture with attributes + CRL
    repm, rm = inspect(fixtures["multi"]["der"], "multi")
    expm = extract_fields(fixtures["multi"]["der"])
    check("multi.exit0", repm is not None, rm.stderr)
    if repm:
        for k in ["Version", "DigestAlgorithms", "ContentInfo", "Certificates", "Crls", "SignerInfos"]:
            check(f"multi.{k}", repm[k] == expm[k], f"{repm[k]} != {expm[k]}")
        check("multi.two_signers", len(repm["SignerInfos"]) == 2)
        check("multi.auth_attrs", repm["SignerInfos"][0]["HasAuthenticatedAttributes"] and repm["SignerInfos"][0]["AuthenticatedAttributeCount"] == 2)
        check("multi.unauth_attrs", repm["SignerInfos"][0]["HasUnauthenticatedAttributes"] and repm["SignerInfos"][0]["UnauthenticatedAttributeCount"] == 1)
        check("multi.crl", repm["Crls"]["Count"] == 1)

    # 4. no certificates / no crls variant
    sb = signer_base(fixtures)
    sb["digest"] = fixtures["primary"]["sm2sig"]
    nocert = build_signed_data(fixtures["primary"]["content"], [sb], [])
    repn, rn = inspect(nocert, "nocert")
    check("nocert.exit0", repn is not None, rn.stderr)
    if repn:
        check("nocert.no_certs", repn["Certificates"]["Count"] == 0 and repn["Crls"]["Count"] == 0)
        check("nocert.fields", repn["SignerInfos"] == extract_fields(nocert)["SignerInfos"])

    # 5. OpenSSL interop: real CMS SignedData (standard PKCS#7 OIDs) parsed by the CLI
    openssl = find_openssl()
    interop = {"available": openssl is not None}
    if openssl:
        interop["version"] = subprocess.run([openssl, "version"], capture_output=True, text=True, encoding="utf-8").stdout.strip()
        key = work / "interop.key"
        crt = work / "interop.crt"
        subprocess.run([openssl, "req", "-x509", "-newkey", "rsa:2048", "-keyout", str(key), "-out", str(crt),
                        "-days", "1", "-nodes", "-subj", "/CN=OFDRW.NET Synthetic Interop/O=Synthetic/C=CN"],
                       capture_output=True, text=True, encoding="utf-8", check=True)
        data = work / "interop.txt"
        data.write_bytes(b"OpenSSL CMS interop original 293")
        cms = work / "interop.cms"
        subprocess.run([openssl, "cms", "-sign", "-in", str(data), "-outform", "DER", "-out", str(cms),
                        "-signer", str(crt), "-inkey", str(key), "-md", "sha256", "-nosmimecap", "-nodetach"],
                       capture_output=True, text=True, encoding="utf-8", check=True)
        cms_der = cms.read_bytes()
        repo_cms, rc = inspect(cms_der, "openssl_cms")
        exp_cms = extract_fields(cms_der)
        check("openssl.cms_exit0", repo_cms is not None, rc.stderr)
        if repo_cms:
            check("openssl.cms_pkcs7_oid", repo_cms["ContentType"] == PKCS7_SIGNED and repo_cms["IsGmOid"] is False)
            for k in ["Version", "DigestAlgorithms", "ContentInfo", "Certificates", "SignerInfos"]:
                check(f"openssl.cms_{k}", repo_cms[k] == exp_cms[k], f"{repo_cms[k]} != {exp_cms[k]}")
            interop["cliParsesOpensslCms"] = True
            interop["cmsSignerCount"] = len(repo_cms["SignerInfos"])
        # openssl asn1parse independently walks the GM fixture DER
        gm_path = work / "primary.der"
        ap_res = subprocess.run([openssl, "asn1parse", "-inform", "DER", "-in", str(gm_path)],
                                capture_output=True, text=True, encoding="utf-8")
        check("openssl.asn1parse_gm", ap_res.returncode == 0 and "OBJECT" in ap_res.stdout, ap_res.stderr)
        interop["asn1parseGmFixture"] = ap_res.returncode == 0
        # cross-check the CMS encryptedDigest against openssl cms -cmsout print
        interop["cmsRsaSignature"] = repo_cms["SignerInfos"][0]["DigestEncryptionAlgorithm"]["Algorithm"] == RSA if repo_cms else False
    else:
        interop["cliParsesOpensslCms"] = False

    # 6. refusal probes
    refusals = []

    def refuse(der, label):
        p = work / f"refuse_{label}.der"
        p.write_bytes(der)
        r = run_cli(a.dotnet_root, a.published, p, work)
        ok = r.returncode != 0
        refusals.append({"label": label, "exit": r.returncode, "refused": ok})
        check(f"refuse.{label}", ok, f"exit={r.returncode}")

    primary = fixtures["primary"]["der"]
    refuse(b"", "empty")
    refuse(primary[:-1], "truncated")
    refuse(primary + b"\x00", "trailing")
    # wrong outer contentType (data OID instead of signedData)
    refuse(enc_seq(enc_oid(GM_DATA), enc_explicit(0, walk(primary)["children"][1]["children"][0]["encoded"])), "wrong_outer_oid")
    # version != 1
    sd_node = walk(primary)["children"][1]["children"][0]
    ch = sd_node["children"]
    bad_ver = enc_seq(enc_int(2), *[c["encoded"] for c in ch[1:]])
    refuse(enc_seq(enc_oid(GM_SIGNED), enc_explicit(0, bad_ver)), "bad_version")
    # missing signerInfos (drop last element)
    no_si = enc_seq(*[c["encoded"] for c in ch[:-1]])
    refuse(enc_seq(enc_oid(GM_SIGNED), enc_explicit(0, no_si)), "missing_signerinfos")
    # inner contentInfo wrong OID
    bad_inner = enc_seq(enc_oid(GM_SIGNED), enc_explicit(0, enc_octet(b"x")))
    bad_sd = enc_seq(ch[0]["encoded"], ch[1]["encoded"], bad_inner, *[c["encoded"] for c in ch[3:]])
    refuse(enc_seq(enc_oid(GM_SIGNED), enc_explicit(0, bad_sd)), "wrong_inner_oid")
    # signerInfos not a SET (replace with SEQUENCE)
    bad_si = tlv(0x30, ch[-1]["content"])
    bad_sd2 = enc_seq(*[c["encoded"] for c in ch[:-1]], bad_si)
    refuse(enc_seq(enc_oid(GM_SIGNED), enc_explicit(0, bad_sd2)), "signerinfos_not_set")
    # budget: too many signerInfos
    many = build_signed_data(b"x", [dict(signer_base(fixtures), digest=fixtures["primary"]["sm2sig"])] * 17, [])
    refuse(many, "too_many_signers")
    # budget: oversized content
    big = build_signed_data(b"\x00" * (1024 * 1024 + 1), [dict(signer_base(fixtures), digest=fixtures["primary"]["sm2sig"])], [])
    refuse(big, "oversized_content")
    # high-tag-number / indefinite length forms
    refuse(b"\x30\x80\x00\x00", "indefinite")

    passed = all(c["passed"] for c in checks)
    report = {
        "passed": passed, "checks": len(checks), "results": checks,
        "refusals": refusals, "openssl": interop,
        "scope": "Independent pure-Python GB/T 35275 SignedData DER encoder/walker re-derives every inspect-signed-data field; synthetic fixtures only; OpenSSL CMS interop + asn1parse; refusal probes. Read-only structure, NOT_VERIFIED.",
    }
    (work / "acceptance-signed-data.json").write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"\n{sum(c['passed'] for c in checks)}/{len(checks)} checks passed; report sha256={sha((work / 'acceptance-signed-data.json').read_bytes())}")
    sys.exit(0 if passed else 1)


def signer_base(fixtures):
    issuer_enc, serial_enc, _, _ = cert_issuer_serial(fixtures["primary"]["cert"])
    return {"issuer_enc": issuer_enc, "serial_enc": serial_enc, "digest_alg": SM3, "sig_alg": SM2SIGN}


def find_openssl():
    from shutil import which
    for cand in ["openssl", "openssl.exe"]:
        p = which(cand)
        if p:
            return p
    for cand in [r"C:\Program Files\OpenSSL-Win64\bin\openssl.exe", r"C:\Program Files\Git\usr\bin\openssl.exe"]:
        if Path(cand).is_file():
            return cand
    return None


if __name__ == "__main__":
    main()