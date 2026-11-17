#!/usr/bin/env python3
"""Independent SES v4/v5 *builder* (write path) acceptance.

A pure-Python DER encoder re-derived from the GM/T 0031 / GB/T 38540 specification
(NOT from the C# implementation) independently builds the same SES seals/signatures
the published `build-ses` CLI must emit, then compares the CLI output byte-for-byte
against both the independent Python build and the committed read-only samples,
parses it back with `inspect-ses`, cross-checks well-formedness with OpenSSL
asn1parse, and exercises refusal probes. Optional-field branches (digest cert list,
seal-level extensions, absent timestamps) are independently built in Python and must
also round-trip byte-exactly. Structure assembly only: nothing is signed, verified,
hashed or encrypted; no private key and no real seal/certificate/SignedValue is read.
Synthetic fixtures only. NOT_VERIFIED.
"""
import argparse, hashlib, json, os, subprocess, sys
from pathlib import Path

SM2_SIGN_SM3 = "1.2.156.10197.1.501"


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


def enc_explicit(no, child):
    return tlv(0xA0 | no, child)


def enc_ia5(s):
    return tlv(0x16, s.encode("ascii"))


def enc_utf8(s):
    return tlv(0x0C, s.encode("utf-8"))


def enc_printable(s):
    return tlv(0x13, s.encode("ascii"))


def enc_gt(s):
    return tlv(0x18, s.encode("ascii"))


def enc_bit(b):
    return tlv(0x03, b"\x00" + b)


def enc_bool(v):
    return tlv(0x01, b"\xff" if v else b"\x00")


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


def dec_int(content):
    return int.from_bytes(content, "big", signed=True)


def sha(b):
    return hashlib.sha256(b).hexdigest()


def hx(b):
    return b.hex()


# ---------- independent SES builder (mirrors upstream SESeal/SES_SealInfo/TBS_Sign/SES_Signature) ----------
def ses_header(version):
    return enc_seq(enc_ia5("ES"), enc_int(version), enc_ia5("OFDRW.NET"))


def ses_property(name, cert_list_type=1):
    if cert_list_type == 1:
        cert_list = enc_seq(enc_octet(bytes([1, 2, 3])), enc_octet(bytes([4, 5])))
    else:
        cert_list = enc_seq(enc_seq(enc_printable("SM3"), enc_octet(bytes([9, 9, 9]))))
    return enc_seq(enc_int(1), enc_utf8(name), enc_int(cert_list_type), cert_list,
                   enc_gt("20260101000000Z"), enc_gt("20260101000000Z"), enc_gt("20360101000000Z"))


def ses_picture():
    return enc_seq(enc_ia5("GIF"), enc_octet(b"GIF89a"), enc_int(40), enc_int(30))


def ses_ext():
    return enc_seq(enc_oid("1.2.3.4"), enc_bool(True), enc_octet(bytes([1, 2])))


def ses_seal_info(version, esid, name, cert_list_type=1, extensions=None):
    parts = [ses_header(version), enc_ia5(esid), ses_property(name, cert_list_type), ses_picture()]
    if extensions is not None:
        parts.append(enc_seq(*extensions))  # SES_SealInfo extDatas is a plain SEQUENCE (not tagged)
    return enc_seq(*parts)


def ses_seal_v4(cert_list_type=1, extensions=None):
    return enc_seq(ses_seal_info(4, "ES-V4-0001", "测试专用章V4", cert_list_type, extensions),
                   enc_octet(bytes([7, 7, 7])), enc_oid(SM2_SIGN_SM3), enc_bit(bytes([0xAB, 0xCD])))


def ses_seal_v5(time_stamp=True, cert_list_type=1, extensions=None):
    parts = [ses_seal_info(5, "ES-V5-0001", "测试专用章V5", cert_list_type, extensions),
             enc_octet(bytes([7, 7, 7])), enc_oid(SM2_SIGN_SM3), enc_bit(bytes([0xAB, 0xCD]))]
    if time_stamp:
        parts.append(enc_explicit(0, enc_bit(bytes([0x11, 0x22]))))
    return enc_seq(*parts)


def ses_signature_v4(optionals=True):
    tbs = [enc_int(4), ses_seal_v4(), enc_gt("20260102030405Z"), enc_bit(bytes([5, 6, 7, 8])), enc_ia5("doc-v4")]
    if optionals:
        tbs.append(enc_explicit(0, enc_seq(ses_ext())))
    parts = [enc_seq(*tbs), enc_octet(bytes([4, 3, 2])), enc_oid(SM2_SIGN_SM3), enc_bit(bytes([0xCC, 0xDD]))]
    if optionals:
        parts.append(enc_explicit(0, enc_bit(bytes([0xEE, 0xFF]))))
    return enc_seq(*parts)


def ses_signature_v5(optionals=True):
    tbs = [enc_int(5), ses_seal_v5(time_stamp=optionals), enc_gt("20260102030405Z"), enc_bit(bytes([5, 6, 7, 8])), enc_ia5("doc-v5")]
    if optionals:
        tbs.append(enc_explicit(0, enc_seq(ses_ext())))
    parts = [enc_seq(*tbs), enc_octet(bytes([4, 3, 2])), enc_oid(SM2_SIGN_SM3), enc_bit(bytes([0xCC, 0xDD]))]
    if optionals:
        parts.append(enc_explicit(0, enc_bit(bytes([0xEE, 0xFF]))))
    return enc_seq(*parts)


def make_fixtures(repo):
    v4s = (repo / "samples/documents/ses-v4/seal-v4.dat").read_bytes()
    v4g = (repo / "samples/documents/ses-v4/signature-v4.dat").read_bytes()
    v5s = (repo / "samples/documents/ses-v5/seal-v5.dat").read_bytes()
    v5g = (repo / "samples/documents/ses-v5/signature-v5.dat").read_bytes()
    primary = {
        "seal-v4": {"der": ses_seal_v4(), "committed": v4s, "version": 4, "kind": "Seal", "signature": False},
        "signature-v4": {"der": ses_signature_v4(), "committed": v4g, "version": 4, "kind": "Signature", "signature": True},
        "seal-v5": {"der": ses_seal_v5(), "committed": v5s, "version": 5, "kind": "Seal", "signature": False},
        "signature-v5": {"der": ses_signature_v5(), "committed": v5g, "version": 5, "kind": "Signature", "signature": True},
    }
    variations = {
        "v4-digest-ext": {"der": ses_seal_v4(cert_list_type=2, extensions=[ses_ext()]), "version": 4, "kind": "Seal", "signature": False},
        "v5-nostamp-digest-ext": {"der": ses_seal_v5(time_stamp=False, cert_list_type=2, extensions=[ses_ext()]), "version": 5, "kind": "Seal", "signature": False},
        "v4-minimal": {"der": ses_signature_v4(optionals=False), "version": 4, "kind": "Signature", "signature": True},
        "v5-minimal": {"der": ses_signature_v5(optionals=False), "version": 5, "kind": "Signature", "signature": True},
    }
    return primary, variations


def cli_env(dotnet_root):
    return dict(os.environ, DOTNET_ROOT=str(dotnet_root), DOTNET_MULTILEVEL_LOOKUP="0",
                DOTNET_GENERATE_ASPNET_CERTIFICATE="false", DOTNET_CLI_TELEMETRY_OPTOUT="1")


def run_cli(dotnet_root, published, argv, work):
    exe = dotnet_root / ("dotnet.exe" if os.name == "nt" else "dotnet")
    return subprocess.run([str(exe), str(published / "Ofdrw.Cli.dll"), *argv],
                          capture_output=True, text=True, encoding="utf-8", env=cli_env(dotnet_root), cwd=str(work))


def emit_samples(repo, primary):
    out = repo / "samples/documents/ses-write"
    out.mkdir(parents=True, exist_ok=True)
    model = {
        "Kind": "SesStructureBuilderKnownAnswer",
        "Standard": "GB/T 38540-2020 (SES v4) / GM/T 0031-2025 (SES v5)",
        "Note": "Synthetic structure-only SES builder fixtures. Each *-built.dat is the output the published build-ses CLI must reproduce byte-for-byte (equal to the committed read-only ses-v4/ses-v5 sample and to an independent pure-Python re-derivation). Certificates, signature values, dataHash, timeStamps and picture data are synthetic placeholders; nothing is signed or verified, no real seal/certificate/private key. v1 write is out of scope (lossy read model).",
        "CryptographicStatus": "NOT_VERIFIED",
    }
    for name, fx in primary.items():
        built = fx["der"]
        (out / f"{name}-built.dat").write_bytes(built)
        model[name] = {"DerBytes": len(built), "DerSha256": sha(built), "DerHex": hx(built),
                       "RoundTripMatches": built == fx["committed"], "Version": fx["version"], "StructureKind": fx["kind"]}
        print(f"emitted {name}-built.dat sha256 {sha(built)} bytes {len(built)}")
    (out / "ses-write-kat.json").write_text(json.dumps(model, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print("emitted samples to", out)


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
    primary, variations = make_fixtures(repo)
    if a.emit_samples:
        emit_samples(repo, primary)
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

    openssl = find_openssl()
    interop = {"available": openssl is not None}
    if openssl:
        interop["version"] = subprocess.run([openssl, "version"], capture_output=True, text=True, encoding="utf-8").stdout.strip()

    def asn1parse(path, label):
        res = subprocess.run([openssl, "asn1parse", "-inform", "DER", "-in", str(path)], capture_output=True, text=True, encoding="utf-8")
        ok = res.returncode == 0 and "SEQUENCE" in res.stdout
        check(f"openssl.asn1parse_{label}", ok, res.stderr)
        return ok

    def exercise(name, fx, use_committed):
        expected = fx["der"]
        # The independent Python build must equal the committed read-only sample (validates the encoder).
        if use_committed:
            check(f"{name}.python_matches_committed", expected == fx["committed"], f"{len(expected)} vs {len(fx['committed'])}")
        src = work / f"{name}-src.dat"
        src.write_bytes(fx["committed"] if use_committed else expected)
        out = work / f"{name}-built.dat"
        argv = ["build-ses", str(src), str(out)] + (["--signature"] if fx["signature"] else [])
        r = run_cli(a.dotnet_root, a.published, argv, work)
        check(f"{name}.exit0", r.returncode == 0, r.stderr)
        rep = json.loads(r.stdout) if r.returncode == 0 else {}
        built = out.read_bytes() if out.exists() else b""
        check(f"{name}.bytes_equal_independent_python", built == expected, f"{len(built)} vs {len(expected)}")
        if use_committed:
            check(f"{name}.bytes_equal_committed", built == fx["committed"])
        if rep:
            check(f"{name}.kind", rep["Kind"] == "SesBuild")
            check(f"{name}.status", rep["CryptographicStatus"] == "NOT_VERIFIED")
            check(f"{name}.version", rep["Version"] == fx["version"], rep["Version"])
            check(f"{name}.structurekind", rep["StructureKind"] == fx["kind"])
            check(f"{name}.derbytes", rep["DerBytes"] == len(expected))
            check(f"{name}.dersha", rep["DerSha256"] == sha(expected))
            check(f"{name}.derhex", rep["Der"] == hx(expected))
            check(f"{name}.roundtrip", rep["RoundTripMatches"] is True)
            check(f"{name}.inputbytes", rep["InputBytes"] == len(src.read_bytes()))
            check(f"{name}.inputsha", rep["InputSha256"] == sha(src.read_bytes()))
            check(f"{name}.outputfile", rep["OutputFile"] == str(out))
        # Parse the built output back with the read-only inspector.
        ri = run_cli(a.dotnet_root, a.published, ["inspect-ses", str(out)] + (["--signature"] if fx["signature"] else []), work)
        check(f"{name}.parseback_exit0", ri.returncode == 0, ri.stderr)
        if ri.returncode == 0:
            repi = json.loads(ri.stdout)
            check(f"{name}.parseback_version", repi["Version"] == fx["version"], repi.get("Version"))
        if openssl:
            interop[f"{name}WellFormed"] = asn1parse(out, name)
        return built

    # 1. The four committed samples: CLI output == independent Python == committed bytes.
    built_primary = {}
    for name, fx in primary.items():
        built_primary[name] = exercise(name, fx, use_committed=True)

    # 2. Optional-field variations independently built in Python must also round-trip byte-exactly.
    for name, fx in variations.items():
        exercise(name, fx, use_committed=False)

    # 3. Committed builder samples re-derive exactly.
    sample_dir = repo / "samples/documents/ses-write"
    model = json.loads((sample_dir / "ses-write-kat.json").read_text(encoding="utf-8"))
    for name, fx in primary.items():
        sb = (sample_dir / f"{name}-built.dat").read_bytes()
        check(f"sample.{name}_matches_fixture", sb == fx["der"])
        check(f"sample.{name}_matches_cli", sb == built_primary[name])
        check(f"sample.{name}_model_sha", model[name]["DerSha256"] == sha(sb))
        check(f"sample.{name}_model_hex", model[name]["DerHex"] == hx(sb))
        check(f"sample.{name}_model_roundtrip", model[name]["RoundTripMatches"] is True)

    # 4. Refusal probes on the published build command.
    refusals = []

    def refuse(argv, label):
        rr = run_cli(a.dotnet_root, a.published, argv, work)
        ok = rr.returncode != 0
        refusals.append({"label": label, "exit": rr.returncode, "refused": ok})
        check(f"refuse.{label}", ok, f"exit={rr.returncode}")

    v1seal = repo / "samples/documents/ses-v1/seal.dat"
    v1sig = repo / "samples/documents/ses-v1/signature.dat"
    # Verify SES v1 lossless read -> build-ses round-trip parity added in increment 307
    for label, src_path, is_sig in [("v1_seal_roundtrip", v1seal, False), ("v1_signature_roundtrip", v1sig, True)]:
        v1_out = work / f"{label}.der"
        rr = run_cli(a.dotnet_root, a.published, ["build-ses", str(src_path), str(v1_out)] + (["--signature"] if is_sig else []), work)
        check(label, rr.returncode == 0 and v1_out.read_bytes() == src_path.read_bytes(), rr.stderr)
    good = work / "signature-v5-src.dat"
    trunc = work / "trunc.dat"
    trunc.write_bytes(primary["signature-v5"]["committed"][:-1])
    trailing = work / "trailing.dat"
    trailing.write_bytes(primary["signature-v5"]["committed"] + b"\x00")
    empty = work / "empty.dat"
    empty.write_bytes(b"")
    big = work / "big.dat"
    big.write_bytes(b"\x00" * (8 * 1024 * 1024 + 1))
    refuse(["build-ses", str(trunc), "--signature"], "truncated")
    refuse(["build-ses", str(trailing), "--signature"], "trailing_byte")
    refuse(["build-ses", str(empty)], "empty_input")
    refuse(["build-ses", str(big)], "oversized_input")
    refuse(["build-ses"], "wrong_argc")
    refuse(["build-ses", str(good), str(work / "signature-v5-built.dat"), "--signature"], "output_exists")

    passed = all(c["passed"] for c in checks)
    report = {
        "passed": passed, "checks": len(checks), "results": checks,
        "refusals": refusals, "openssl": interop,
        "scope": "Independent pure-Python SES v4/v5 builder: the published build-ses CLI output must equal the independent Python build and the committed read-only samples byte-for-byte; optional-field variations (digest cert list, seal-level extensions, absent timestamps) round-trip byte-exactly; inspect-ses parse-back; OpenSSL asn1parse well-formedness; refusal probes (v1 unsupported, truncated, trailing, empty, oversized, wrong argc, output exists). Structure assembly only, NOT_VERIFIED, synthetic fixtures, no private key/real seal/certificate/SignedValue.",
    }
    (work / "acceptance-ses-write.json").write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"\n{sum(c['passed'] for c in checks)}/{len(checks)} checks passed; report sha256={sha((work / 'acceptance-ses-write.json').read_bytes())}")
    sys.exit(0 if passed else 1)


if __name__ == "__main__":
    main()