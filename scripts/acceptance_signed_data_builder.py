#!/usr/bin/env python3
"""Independent GB/T 35275 SignedData *builder* (write path) acceptance.

A pure-Python DER encoder/walker re-derived from the specification (NOT from the C#
implementation) independently builds the same SignedData the published
`build-signed-data` CLI must emit, then compares the CLI output byte-for-byte,
parses it back with `inspect-signed-data`, cross-checks well-formedness with OpenSSL
asn1parse, and exercises refusal probes. The single-signer CLI output must equal both
the independent Python build and the committed 293 read-only KAT byte-for-byte. The
multi-signer builder path is byte-verified against an independent encoder in the C#
test suite (SignedDataBuilderTests); here the multi fixture is an independent Python
structure sample that the reader must parse. Structure assembly only: nothing is
signed, verified, hashed or encrypted; no private key and no real SignedValue or
certificate is read. Synthetic fixtures only. NOT_VERIFIED.
"""
import argparse, hashlib, json, os, subprocess, sys
from pathlib import Path

GM_SIGNED = "1.2.156.10197.6.1.4.2.2"
GM_DATA = "1.2.156.10197.6.1.4.2.1"
SM3 = "1.2.156.10197.1.401"
SM2SIGN = "1.2.156.10197.1.301.1"

OID_NAMES = {
    GM_SIGNED: "gmSignedData", GM_DATA: "gmData", SM3: "sm3", SM2SIGN: "sm2Sign",
    "1.2.156.10197.1.301.3": "sm2Encrypt", "1.2.840.113549.1.1.1": "rsaEncryption",
    "1.2.840.113549.1.1.11": "sha256WithRSAEncryption", "2.16.840.1.101.3.4.2.1": "sha256",
}
ATTR_NAMES = {
    "2.5.4.3": "CN", "2.5.4.6": "C", "2.5.4.7": "L", "2.5.4.8": "ST", "2.5.4.10": "O",
    "2.5.4.11": "OU", "2.5.4.5": "serialNumber", "1.2.840.113549.1.9.1": "emailAddress",
}


# ---------- independent DER encoder (spec-derived, not from C#) ----------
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
    if t in (0x13, 0x16):
        return c.decode("ascii")
    if t == 0x0C:
        return c.decode("utf-8")
    if t == 0x1E:
        return c.decode("utf-16-be")
    raise ValueError(f"unsupported DirectoryString tag {t:#x}")


def name_dn(name_node):
    rdns = []
    for rdn in name_node["children"]:
        parts = []
        for atv in rdn["children"]:
            oid = dec_oid(atv["children"][0]["content"])
            parts.append(ATTR_NAMES.get(oid, oid) + "=" + dec_string(atv["children"][1]))
        rdns.append("+".join(parts))
    return ",".join(rdns)


def sha(b):
    return hashlib.sha256(b).hexdigest()


def hx(b):
    return b.hex()


def cert_issuer_serial(cert_der):
    tbs = walk(cert_der)["children"][0]["children"]
    i = 1 if tbs[0]["tag"] == 0xA0 else 0
    return tbs[i + 2]["encoded"], tbs[i]["encoded"], name_dn(tbs[i + 2]), tbs[i]["content"]


# ---------- independent SignedData builder (mirrors upstream SignedDataBuilder) ----------
def build_signed_data(content, signers, certs):
    da = enc_set(enc_seq(enc_oid(SM3)))
    inner = enc_seq(enc_oid(GM_DATA), enc_explicit(0, enc_octet(content)))
    parts = [enc_int(1), da, inner, enc_implicit_set(0, *certs)]
    sis = []
    for s in signers:
        ias = enc_seq(s["issuer_enc"], s["serial_enc"])
        sis.append(enc_seq(enc_int(1), ias, enc_seq(enc_oid(SM3)), enc_seq(enc_oid(SM2SIGN)), enc_octet(s["digest"])))
    parts.append(enc_set(*sis))
    return enc_seq(enc_oid(GM_SIGNED), enc_explicit(0, enc_seq(*parts)))


def alg_report(alg_node):
    kids = alg_node["children"]
    oid = dec_oid(kids[0]["content"])
    return {"Algorithm": oid, "AlgorithmName": OID_NAMES.get(oid), "Parameters": hx(kids[1]["encoded"]) if len(kids) > 1 else None}


def extract_fields(der):
    outer = walk(der)["children"]
    ct = dec_oid(outer[0]["content"])
    ch = outer[1]["children"][0]["children"]
    version = dec_int(ch[0]["content"])
    da = [alg_report(a) for a in ch[1]["children"]]
    inner = ch[2]["children"]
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
        ias = sc[1]["children"]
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
        sis.append({
            "Version": dec_int(sc[0]["content"]), "Issuer": name_dn(ias[0]), "IssuerRdnCount": len(ias[0]["children"]),
            "SerialNumber": hx(ias[1]["content"]), "DigestAlgorithm": alg_report(sc[2]),
            "DigestEncryptionAlgorithm": sig_alg, "EncryptedDigestBytes": len(enc_digest),
            "EncryptedDigestSha256": sha(enc_digest), "EncryptedDigestHex": hx(enc_digest),
            "HasAuthenticatedAttributes": has_auth, "AuthenticatedAttributeCount": auth_count,
            "HasUnauthenticatedAttributes": has_unauth, "UnauthenticatedAttributeCount": unauth_count,
        })
    return {
        "ContentType": ct, "ContentTypeName": OID_NAMES.get(ct), "IsGmOid": ct == GM_SIGNED,
        "Version": version, "DigestAlgorithms": da,
        "ContentInfo": {"ContentType": dec_oid(inner[0]["content"]), "ContentTypeName": OID_NAMES.get(dec_oid(inner[0]["content"])),
                        "ContentBytes": len(content), "ContentSha256": sha(content), "ContentHex": hx(content)},
        "Certificates": {"Count": len(certs), "Items": [{"Index": i, "ByteLength": len(c), "Sha256": sha(c)} for i, c in enumerate(certs)]},
        "Crls": {"Count": len(crls), "Items": [{"Index": i, "ByteLength": len(c), "Sha256": sha(c)} for i, c in enumerate(crls)]},
        "SignerInfos": sis,
    }


# ---------- fixtures ----------
def make_fixtures(repo):
    cert3 = (repo / "samples/documents/x509-cert/cert-v3.der").read_bytes()
    cert1 = (repo / "samples/documents/x509-cert/cert-v1.der").read_bytes()
    ie3, se3, dn3, sn3 = cert_issuer_serial(cert3)
    ie1, se1, dn1, sn1 = cert_issuer_serial(cert1)
    # Same synthetic inputs as the committed 293 read-only KAT: a 32-byte content placeholder (SHA-256 of a
    # fixed string, NOT a real SM3 digest) and a synthetic SM2Signature-shaped SEQUENCE (NOT a real signature).
    content = hashlib.sha256(b"OFDRW.NET synthetic signed original 293").digest()
    r = int.from_bytes(hashlib.sha256(b"synthetic-r").digest(), "big") % (1 << 256)
    s = int.from_bytes(hashlib.sha256(b"synthetic-s").digest(), "big") % (1 << 256)
    sm2sig = enc_seq(enc_int(r), enc_int(s))
    signer3 = {"issuer_enc": ie3, "serial_enc": se3, "digest": sm2sig}
    primary = build_signed_data(content, [signer3], [cert3])
    # Multi-signer builder shape: two signers (cert-v3 + cert-v1) plus one extra certificate, no attrs/crls.
    sig2 = enc_seq(enc_int(r ^ 1), enc_int(s ^ 1))
    signer1 = {"issuer_enc": ie1, "serial_enc": se1, "digest": sig2}
    multi = build_signed_data(content, [signer3, signer1], [cert3, cert1, cert3])
    return {
        "primary": {"der": primary, "content": content, "sm2sig": sm2sig, "cert": cert3, "issuer_dn": dn3, "serial": sn3},
        "multi": {"der": multi, "content": content, "cert3": cert3, "cert1": cert1},
    }


def cli_env(dotnet_root):
    return dict(os.environ, DOTNET_ROOT=str(dotnet_root), DOTNET_MULTILEVEL_LOOKUP="0",
                DOTNET_GENERATE_ASPNET_CERTIFICATE="false", DOTNET_CLI_TELEMETRY_OPTOUT="1")


def run_cli(dotnet_root, published, argv, work):
    exe = dotnet_root / ("dotnet.exe" if os.name == "nt" else "dotnet")
    return subprocess.run([str(exe), str(published / "Ofdrw.Cli.dll"), *argv],
                          capture_output=True, text=True, encoding="utf-8", env=cli_env(dotnet_root), cwd=str(work))


def emit_samples(repo, fixtures):
    out = repo / "samples/documents/signed-data-builder"
    out.mkdir(parents=True, exist_ok=True)
    primary, multi = fixtures["primary"], fixtures["multi"]
    (out / "build-kat.der").write_bytes(primary["der"])
    (out / "build-multi.der").write_bytes(multi["der"])
    model = {
        "Kind": "SignedDataBuilderKnownAnswer",
        "Standard": "GB/T 35275-2017 8.1 (SignedData) / 6.10 (ContentInfo)",
        "Note": "Synthetic structure-only builder fixtures. build-kat.der is the single-signer output the published build-signed-data CLI must reproduce byte-for-byte (equal to the committed 293 read-only signed-data-kat.der). build-multi.der is an independent Python re-derivation of the multi-signer builder shape (two signers plus one extra certificate, no attributes/CRLs); the C# multi-signer builder is byte-verified against an independent encoder in SignedDataBuilderTests. The content is a synthetic 32-byte placeholder (not a real SM3 digest) and the signatures are synthetic SM2Signature-shaped SEQUENCEs (not real signatures). Nothing is signed or verified; no real SignedValue/certificate/private key.",
        "Kat": {"DerBytes": len(primary["der"]), "DerSha256": sha(primary["der"]), "Fields": extract_fields(primary["der"])},
        "Multi": {"DerBytes": len(multi["der"]), "DerSha256": sha(multi["der"]), "Fields": extract_fields(multi["der"])},
        "CryptographicStatus": "NOT_VERIFIED",
    }
    (out / "signed-data-builder-kat.json").write_text(json.dumps(model, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print("emitted samples to", out)
    print("build-kat.der sha256", sha(primary["der"]), "bytes", len(primary["der"]))
    print("build-multi.der sha256", sha(multi["der"]), "bytes", len(multi["der"]))


def find_openssl():
    from shutil import which
    for cand in ["openssl", "openssl.exe"]:
        p = which(cand)
        if p:
            return p
    for cand in [r"C:\Program Files\Git\ucrt64\bin\openssl.exe", r"C:\Program Files\OpenSSL-Win64\bin\openssl.exe", r"C:\Program Files\Git\usr\bin\openssl.exe"]:
        if Path(cand).is_file():
            return cand
    return None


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
    a.published = a.published.resolve()
    a.dotnet_root = a.dotnet_root.resolve()
    work = a.work_dir.resolve()
    work.mkdir(parents=True, exist_ok=False)
    checks = []

    def check(name, ok, detail=""):
        checks.append({"name": name, "passed": bool(ok), "detail": detail})
        print(("PASS " if ok else "FAIL ") + name + ("" if ok else " :: " + str(detail)))

    primary = fixtures["primary"]
    expected = primary["der"]
    committed_kat = (repo / "samples/documents/signed-data/signed-data-kat.der").read_bytes()
    check("fixture.matches_committed_293_kat", expected == committed_kat)

    # 1. single-signer CLI build must equal the independent Python build and the committed KAT byte-for-byte.
    pf, sf, cf, out = work / "p.bin", work / "s.bin", work / "c.der", work / "built.der"
    pf.write_bytes(primary["content"])
    sf.write_bytes(primary["sm2sig"])
    cf.write_bytes(primary["cert"])
    r = run_cli(a.dotnet_root, a.published, ["build-signed-data", str(pf), str(sf), str(cf), str(out)], work)
    check("build.exit0", r.returncode == 0, r.stderr)
    rep = json.loads(r.stdout) if r.returncode == 0 else {}
    built = out.read_bytes() if out.exists() else b""
    check("build.bytes_equal_independent_python", built == expected, f"{len(built)} vs {len(expected)}")
    check("build.bytes_equal_committed_kat", built == committed_kat)
    if rep:
        check("build.kind", rep["Kind"] == "SignedDataBuild")
        check("build.status", rep["CryptographicStatus"] == "NOT_VERIFIED")
        check("build.derbytes", rep["DerBytes"] == len(expected))
        check("build.dersha", rep["DerSha256"] == sha(expected))
        check("build.derhex", rep["Der"] == hx(expected))
        check("build.roundtrip", rep["RoundTripMatches"] is True)
        check("build.plaintext_bytes", rep["PlaintextBytes"] == len(primary["content"]))
        check("build.plaintext_sha", rep["PlaintextSha256"] == sha(primary["content"]))
        check("build.signature_bytes", rep["SignatureBytes"] == len(primary["sm2sig"]))
        check("build.signature_sha", rep["SignatureSha256"] == sha(primary["sm2sig"]))
        check("build.cert_bytes", rep["CertificateBytes"] == len(primary["cert"]))
        check("build.cert_sha", rep["CertificateSha256"] == sha(primary["cert"]))
        check("build.contenttype", rep["ContentType"] == GM_SIGNED)
        check("build.isgm", rep["IsGmOid"] is True)
        check("build.version", rep["Version"] == 1)
        check("build.certcount", rep["CertificateCount"] == 1)
        check("build.signercount", rep["SignerCount"] == 1)
        check("build.issuer", rep["Issuer"] == primary["issuer_dn"], rep["Issuer"])
        check("build.serial", rep["SerialNumber"] == hx(primary["serial"]))
        check("build.outputfile", rep["OutputFile"] == str(out))

    # 2. parse the CLI output back with the read-only inspector; every field equals the independent extraction.
    ri = run_cli(a.dotnet_root, a.published, ["inspect-signed-data", str(out)], work)
    check("parseback.exit0", ri.returncode == 0, ri.stderr)
    if ri.returncode == 0:
        repi = json.loads(ri.stdout)
        expf = extract_fields(expected)
        for k in ["ContentType", "ContentTypeName", "IsGmOid", "Version", "DigestAlgorithms", "ContentInfo", "Certificates", "Crls", "SignerInfos"]:
            check(f"parseback.{k}", repi[k] == expf[k], f"{repi[k]} != {expf[k]}")

    # 3. committed builder samples re-derive exactly.
    sample_dir = repo / "samples/documents/signed-data-builder"
    bkat = (sample_dir / "build-kat.der").read_bytes()
    bmulti = (sample_dir / "build-multi.der").read_bytes()
    bmodel = json.loads((sample_dir / "signed-data-builder-kat.json").read_text(encoding="utf-8"))
    check("sample.build_kat_matches_fixture", bkat == expected)
    check("sample.build_kat_matches_cli", bkat == built)
    check("sample.model_kat_sha", bmodel["Kat"]["DerSha256"] == sha(bkat))
    check("sample.model_kat_fields", bmodel["Kat"]["Fields"] == extract_fields(bkat))
    check("sample.build_multi_matches_fixture", bmulti == fixtures["multi"]["der"])
    check("sample.model_multi_sha", bmodel["Multi"]["DerSha256"] == sha(bmulti))
    check("sample.model_multi_fields", bmodel["Multi"]["Fields"] == extract_fields(bmulti))

    # 4. multi-signer builder shape (independent Python fixture) parses back correctly.
    mp = work / "multi.der"
    mp.write_bytes(fixtures["multi"]["der"])
    rm = run_cli(a.dotnet_root, a.published, ["inspect-signed-data", str(mp)], work)
    check("multi.exit0", rm.returncode == 0, rm.stderr)
    if rm.returncode == 0:
        repm = json.loads(rm.stdout)
        expm = extract_fields(fixtures["multi"]["der"])
        for k in ["Version", "DigestAlgorithms", "ContentInfo", "Certificates", "Crls", "SignerInfos"]:
            check(f"multi.{k}", repm[k] == expm[k], f"{repm[k]} != {expm[k]}")
        check("multi.two_signers", len(repm["SignerInfos"]) == 2)
        check("multi.three_certs", repm["Certificates"]["Count"] == 3)
        check("multi.no_crls", repm["Crls"]["Count"] == 0)
        check("multi.no_attrs", all(not s["HasAuthenticatedAttributes"] and not s["HasUnauthenticatedAttributes"] for s in repm["SignerInfos"]))

    # 5. OpenSSL well-formedness cross-check (GM OIDs are not standard CMS, so asn1parse, not cms -verify).
    openssl = find_openssl()
    interop = {"available": openssl is not None}
    if openssl:
        interop["version"] = subprocess.run([openssl, "version"], capture_output=True, text=True, encoding="utf-8").stdout.strip()

        def asn1parse(path, label):
            res = subprocess.run([openssl, "asn1parse", "-inform", "DER", "-in", str(path)], capture_output=True, text=True, encoding="utf-8")
            ok = res.returncode == 0 and "OBJECT" in res.stdout and "SEQUENCE" in res.stdout
            check(f"openssl.asn1parse_{label}", ok, res.stderr)
            return ok

        interop["builtDerWellFormed"] = asn1parse(out, "built")
        interop["multiDerWellFormed"] = asn1parse(mp, "multi")
        # The certificate the builder embedded must itself be well-formed DER.
        embedded_cert = walk(built)["children"][1]["children"][0]["children"][3]["children"][0]["encoded"]
        ecp = work / "embedded-cert.der"
        ecp.write_bytes(embedded_cert)
        interop["embeddedCertWellFormed"] = asn1parse(ecp, "embedded_cert")
        check("openssl.embedded_cert_equals_input", embedded_cert == primary["cert"])
    else:
        interop["builtDerWellFormed"] = False

    # 6. refusal probes on the published build command.
    refusals = []

    def refuse(argv, label):
        rr = run_cli(a.dotnet_root, a.published, argv, work)
        ok = rr.returncode != 0
        refusals.append({"label": label, "exit": rr.returncode, "refused": ok})
        check(f"refuse.{label}", ok, f"exit={rr.returncode}")

    empty = work / "empty.bin"
    empty.write_bytes(b"")
    badcert = work / "badcert.der"
    badcert.write_bytes(enc_octet(b"\x01\x02\x03"))
    trunc = work / "trunc.der"
    trunc.write_bytes(primary["cert"][:-1])
    big = work / "big.bin"
    big.write_bytes(b"\x00" * (1024 * 1024 + 1))
    refuse(["build-signed-data", str(empty), str(sf), str(cf), str(work / "r1.der")], "empty_plaintext")
    refuse(["build-signed-data", str(pf), str(empty), str(cf), str(work / "r2.der")], "empty_signature")
    refuse(["build-signed-data", str(pf), str(sf), str(empty), str(work / "r3.der")], "empty_certificate")
    refuse(["build-signed-data", str(pf), str(sf), str(badcert), str(work / "r4.der")], "malformed_certificate")
    refuse(["build-signed-data", str(pf), str(sf), str(trunc), str(work / "r5.der")], "truncated_certificate")
    refuse(["build-signed-data", str(big), str(sf), str(cf), str(work / "r6.der")], "oversized_plaintext")
    refuse(["build-signed-data", str(pf), str(sf)], "wrong_argc")
    # FileMode.CreateNew refuses to clobber an existing output file.
    refuse(["build-signed-data", str(pf), str(sf), str(cf), str(out)], "output_exists")

    passed = all(c["passed"] for c in checks)
    report = {
        "passed": passed, "checks": len(checks), "results": checks,
        "refusals": refusals, "openssl": interop,
        "scope": "Independent pure-Python GB/T 35275 SignedData builder: the published build-signed-data CLI output must equal the independent Python build and the committed 293 KAT byte-for-byte; inspect-signed-data parse-back; OpenSSL asn1parse well-formedness; refusal probes. Multi-signer builder byte-equality is covered by SignedDataBuilderTests. Structure assembly only, NOT_VERIFIED, synthetic fixtures, no private key/real SignedValue.",
    }
    (work / "acceptance-signed-data-builder.json").write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"\n{sum(c['passed'] for c in checks)}/{len(checks)} checks passed; report sha256={sha((work / 'acceptance-signed-data-builder.json').read_bytes())}")
    sys.exit(0 if passed else 1)


if __name__ == "__main__":
    main()