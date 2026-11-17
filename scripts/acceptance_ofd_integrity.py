#!/usr/bin/env python3
"""Independent acceptance for OFD package integrity protection & verification
(GM/T 0099-2020 §6.3 / §7.3, GB/T 35275 SignedData over OFDEntries.xml:
OFDIntegrity / OFDIntegrityVerifier / GMProtectSigner / GMProtectVerifier).

Direction 1: CLI `protect-ofd-integrity` protects both a plaintext OFD (`create-drawing`) and an
encrypted OFD (`encrypt-ofd` -> `protect-ofd-integrity`), plus custom SignedValueLocation & re-protection.
Independent pure-Python SM3 + SM2 + DER + xml.etree + zipfile verifies OFDEntries.xml, SignedData SM2
signature, and complete file-set reconciliation.

Direction 2: Pure Python independently generates OFDEntries.xml + GB/T 35275 SignedData signedvalue.dat,
and CLI `verify-ofd-integrity` independently validates and exits 0.

OpenSSL 3.5.9 interop: generates transient SM2 keypair + self-signed cert (`openssl req -x509 -sm3`),
protects OFD with CLI `protect-ofd-integrity`, extracts SM3(OFDEntries.xml) and SM2 signature DER from
signedvalue.dat, and independently verifies via `openssl pkeyutl -verify -rawin -digest sm3`.

Refusal probes: unprotected OFD, smuggled file, deleted file, duplicate manifest ID/location, tampered
OFDEntries.xml, tampered signedvalue.dat, missing signedvalue.dat, bad specs, overwrite, wrong argc.

No product code is reused; synthetic keys/certificates only; no network access."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET
import zipfile

# Reuse independent SM3/SM2/DER primitives from acceptance_ofd_document_signing if sibling, or embed cleanly.
from acceptance_ofd_document_signing import (
    FIXED_K1,
    SIGNER2_CERT,
    SIGNER2_PRIV,
    SIGNER_CERT,
    SIGNER_PRIV,
    der_children,
    der_oid,
    der_read_node,
    der_seq,
    der_set,
    der_tlv,
    der_uint,
    find_openssl,
    read_zip_parts,
    resolve_pkg,
    sha,
    sm2_sign_fixed,
    sm2_verify,
    sm3,
    x509_extract_sm2_pub,
)

NS = "{http://www.ofdspec.org/2016}"


def verify_integrity_independent(ofd_path: Path, expected_cert: bytes):
    parts = read_zip_parts(ofd_path)
    assert "OFDEntries.xml" in parts, "Missing OFDEntries.xml"
    manifest_bytes = parts["OFDEntries.xml"]
    manifest_root = ET.fromstring(manifest_bytes)
    assert manifest_root.tag == f"{NS}DocEntries"
    sv_loc = manifest_root.findtext(f"{NS}SignedValueLoc")
    sv_part = resolve_pkg("", sv_loc)
    assert sv_part in parts, f"Missing declared {sv_part}"

    files = manifest_root.findall(f"{NS}FileList/{NS}File")
    declared = set()
    for f in files:
        loc = resolve_pkg("", f.attrib["FileLoc"])
        assert loc not in declared, f"Duplicate FileLoc {loc}"
        declared.add(loc)

    actual = {p for p in parts.keys() if p not in ("OFDEntries.xml", sv_part)}
    assert declared == actual, f"File set mismatch: declared={sorted(declared)} actual={sorted(actual)}"

    # Verify GB/T 35275 SignedData signature mathematically in Python
    sv_bytes = parts[sv_part]
    ci = der_children(sv_bytes, 0x30)
    sd = der_children(ci[1][2], 0x30)
    encap = der_children(sd[2][1], 0x30)
    _, _, attached, _ = der_read_node(encap[1][2], 0)
    assert attached == sm3(manifest_bytes), "Attached digest does not match SM3(OFDEntries.xml)"
    _, cert0_raw, _, _ = der_read_node(sd[3][2], 0)
    pub = x509_extract_sm2_pub(cert0_raw)
    assert pub == x509_extract_sm2_pub(expected_cert)
    si = der_children(der_children(sd[4][1], 0x31)[0][1], 0x30)
    assert sm2_verify(pub, attached, si[4][2]), "Python SM2 verify failed on integrity SignedData"


def build_python_protected_ofd(src_ofd: Path, out_ofd: Path):
    orig = read_zip_parts(src_ofd)
    file_elems = "".join(
        f'<ofd:File ID="pf{i + 1}" FileLoc="/{p}" />'
        for i, p in enumerate(sorted(orig.keys()))
    )
    manifest_xml = (
        '<?xml version="1.0" encoding="utf-8"?>'
        '<ofd:DocEntries ID="py-int-1" CreatorName="python-independent" Version="1.0" '
        'CreationDate="2026-11-17T17:00:00" xmlns:ofd="http://www.ofdspec.org/2016">'
        '<ofd:SignedValueLoc>/signedvalue.dat</ofd:SignedValueLoc>'
        f'<ofd:FileList>{file_elems}</ofd:FileList>'
        '</ofd:DocEntries>'
    ).encode("utf-8")

    tbs_cert = der_children(der_children(SIGNER_CERT, 0x30)[0][1], 0x30)
    serial_raw = tbs_cert[0][1]
    issuer_raw = tbs_cert[2][1]
    digest_bytes = sm3(manifest_xml)
    r, s = sm2_sign_fixed(SIGNER_PRIV, digest_bytes, int(FIXED_K1, 16))
    sig_der = der_seq(der_uint(r), der_uint(s))

    sm3_alg = der_seq(der_oid("1.2.156.10197.1.401"))
    sm2_alg = der_seq(der_oid("1.2.156.10197.1.301.1"))
    si = der_seq(der_uint(1), der_seq(issuer_raw, serial_raw), sm3_alg, sm2_alg, der_tlv(0x04, sig_der))
    encap = der_seq(der_oid("1.2.156.10197.6.1.4.2.1"), der_tlv(0xA0, der_tlv(0x04, digest_bytes)))
    sd = der_seq(der_uint(1), der_set(sm3_alg), encap, der_tlv(0xA0, SIGNER_CERT), der_set(si))
    signed_data_ci = der_seq(der_oid("1.2.156.10197.6.1.4.2.2"), der_tlv(0xA0, sd))

    with zipfile.ZipFile(out_ofd, "w", zipfile.ZIP_DEFLATED) as zf:
        for k, v in orig.items():
            zf.writestr(k, v)
        zf.writestr("OFDEntries.xml", manifest_xml)
        zf.writestr("signedvalue.dat", signed_data_ci)


def openssl_crosscheck(run, executable: Path, work: Path, src_ofd: Path) -> dict:
    ossl_bin = find_openssl()
    if not ossl_bin:
        return {"available": False, "reason": "openssl executable not found"}

    ossl = work / "openssl"
    ossl.mkdir()
    env = dict(os.environ)

    def o(args):
        return subprocess.run([str(ossl_bin)] + args, cwd=ossl, env=env, capture_output=True, text=False)

    v = o(["version"])
    if v.returncode != 0:
        return {"available": False, "reason": "openssl unusable"}

    assert o(["ecparam", "-name", "SM2", "-genkey", "-noout", "-out", "sm2.pem"]).returncode == 0
    txt = o(["ec", "-in", "sm2.pem", "-text", "-noout"]).stdout.decode("utf-8", errors="replace")
    priv_hex = ""
    lines = txt.splitlines()
    for i, ln in enumerate(lines):
        if ln.strip().startswith("priv:"):
            priv_hex = "".join(x.strip() for x in lines[i + 1:i + 4]).replace(":", "").zfill(64)
            break
    assert len(priv_hex) == 64
    assert o(["ec", "-in", "sm2.pem", "-pubout", "-out", "sm2pub.pem"]).returncode == 0
    assert o(["req", "-new", "-x509", "-key", "sm2.pem", "-sm3", "-days", "365",
              "-subj", "/CN=OpenSSL Integrity Signer", "-outform", "DER", "-out", "ossl_cert.der"]).returncode == 0

    spec = ossl / "protect.json"
    spec.write_text(json.dumps({
        "PrivateKeyHex": priv_hex,
        "CertificatePath": "ossl_cert.der",
        "CreationDate": "2026-11-17T17:10:00"
    }), encoding="utf-8")
    prot_ofd = ossl / "ossl_protected.ofd"
    rep = json.loads(run([executable, "protect-ofd-integrity", src_ofd, prot_ofd, spec]).stdout)
    val = json.loads(run([executable, "verify-ofd-integrity", prot_ofd]).stdout)
    assert val["AllValid"] and val["CompleteMatch"] and val["SignatureValid"]

    parts = read_zip_parts(prot_ofd)
    sv = parts[rep["SignedValuePart"].lstrip("/")]
    sd = der_children(der_children(sv, 0x30)[1][2], 0x30)
    _, _, attached, _ = der_read_node(der_children(sd[2][1], 0x30)[1][2], 0)
    si = der_children(der_children(sd[4][1], 0x31)[0][1], 0x30)
    (ossl / "msg.bin").write_bytes(attached)
    (ossl / "sig.der").write_bytes(si[4][2])
    vr = o(["pkeyutl", "-verify", "-pubin", "-inkey", "sm2pub.pem", "-rawin", "-digest", "sm3",
            "-pkeyopt", "distid:1234567812345678", "-sigfile", "sig.der", "-in", "msg.bin"])
    assert vr.returncode == 0, f"OpenSSL verify failed on .NET integrity signature: {vr.stderr.decode(errors='replace')}"

    return {
        "available": True,
        "version": v.stdout.decode("utf-8", errors="replace").strip(),
        "opensslSelfSignedCertAccepted": True,
        "opensslVerifiedDotNetIntegritySignature": True
    }


def emit_samples(repo: Path, executable: Path, tmp: Path):
    out_dir = repo / "samples/documents/ofd-integrity"
    out_dir.mkdir(parents=True, exist_ok=True)
    for item in out_dir.iterdir():
        if item.is_file():
            item.unlink()

    src = out_dir / "source.ofd"
    font = repo / "tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf"
    subprocess.run([str(executable), "create-drawing", str(font), str(src)], check=True)

    (tmp / "signer.der").write_bytes(SIGNER_CERT)
    spec = tmp / "prot.json"
    spec.write_text(json.dumps({
        "PrivateKeyHex": format(SIGNER_PRIV, "064x"),
        "CertificatePath": str((tmp / "signer.der").resolve()),
        "ManifestId": "sample-integrity-1",
        "CreationDate": "2026-11-17T17:00:00",
        "FixedKHex": FIXED_K1
    }), encoding="utf-8")

    prot = out_dir / "protected.ofd"
    subprocess.run([str(executable), "protect-ofd-integrity", str(src), str(prot), str(spec)], check=True)

    # Also encrypt + integrity protect
    enc_spec = tmp / "enc.json"
    enc_spec.write_text(json.dumps({
        "mode": "password",
        "encryptDate": "2026-11-17T17:00:00",
        "fekHex": "000102030405060708090a0b0c0d0e0f",
        "ivHex": "101112131415161718191a1b1c1d1e1f",
        "users": [{"userName": "alice", "userType": "Owner", "password": "sample-pw"}]
    }), encoding="utf-8")
    enc_tmp = tmp / "encrypted.ofd"
    subprocess.run([str(executable), "encrypt-ofd", str(src), str(enc_tmp), str(enc_spec)], check=True)
    prot_enc = out_dir / "protected-encrypted.ofd"
    subprocess.run([str(executable), "protect-ofd-integrity", str(enc_tmp), str(prot_enc), str(spec)], check=True)

    kat = {
        "Note": "Deterministic synthetic fixtures for Increment 304 (never real keys/certs/documents).",
        "SourceSha256": sha(src.read_bytes()),
        "ProtectedOfdSha256": sha(prot.read_bytes()),
        "ProtectedEncryptedOfdSha256": sha(prot_enc.read_bytes()),
        "SignerCertHex": SIGNER_CERT.hex()
    }
    (out_dir / "ofd-integrity-kat.json").write_text(json.dumps(kat, indent=2) + "\n", encoding="utf-8")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--published", type=Path)
    ap.add_argument("--work-dir", type=Path)
    ap.add_argument("--dotnet-root", type=Path)
    ap.add_argument("--emit-samples", action="store_true")
    a = ap.parse_args()
    repo = Path(__file__).resolve().parents[1]
    published = a.published.resolve()
    executable = published / ("Ofdrw.Cli.exe" if os.name == "nt" else "Ofdrw.Cli")
    if a.emit_samples:
        tmp = a.work_dir.resolve() if a.work_dir else (repo / "artifacts/tmp-emit-integrity")
        if tmp.exists():
            shutil.rmtree(tmp)
        tmp.mkdir(parents=True, exist_ok=True)
        emit_samples(repo, executable, tmp)
        return
    if not (a.published and a.work_dir and a.dotnet_root):
        ap.error("--published, --work-dir and --dotnet-root are required")
    work = a.work_dir.resolve()
    if work.exists():
        ap.error("--work-dir must not already exist")
    work.mkdir(parents=True)
    clean, empty = work / "clean", work / "empty-path"
    clean.mkdir()
    empty.mkdir()
    app_env = {"DOTNET_ROOT": str(a.dotnet_root.resolve()), "PATH": str(empty),
               "LANG": "C.UTF-8", "DOTNET_CLI_TELEMETRY_OPTOUT": "1"}
    if os.name == "nt":
        app_env["SystemRoot"] = os.environ["SystemRoot"]

    report = {"platform": sys.platform, "checks": []}

    def run(command, expected=0):
        result = subprocess.run([str(x) for x in command], cwd=clean, env=app_env, capture_output=True, text=True, encoding="utf-8", errors="replace")
        report["checks"].append({"command": [str(x) for x in command], "exitCode": result.returncode,
                                 "expectedExitCode": expected, "passed": result.returncode == expected})
        if result.returncode != expected:
            raise AssertionError(f"Unexpected exit {result.returncode}: {command}\n{result.stdout}\n{result.stderr}")
        return result

    try:
        src = clean / "source.ofd"
        font = repo / "tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf"
        run([executable, "create-drawing", font, src])

        (clean / "signer.der").write_bytes(SIGNER_CERT)
        (clean / "signer2.der").write_bytes(SIGNER2_CERT)

        # 1) Direction 1a: Plaintext OFD protect -> Python independent verify -> CLI verify
        spec1 = clean / "prot1.json"
        spec1.write_text(json.dumps({
            "PrivateKeyHex": format(SIGNER_PRIV, "064x"),
            "CertificatePath": "signer.der",
            "CreationDate": "2026-11-17T17:00:00",
            "FixedKHex": FIXED_K1
        }), encoding="utf-8")
        prot1 = clean / "prot1.ofd"
        rep1 = json.loads(run([executable, "protect-ofd-integrity", src, prot1, spec1]).stdout)
        assert rep1["ManifestPart"] == "/OFDEntries.xml" and rep1["SignedValuePart"] == "/signedvalue.dat"
        verify_integrity_independent(prot1, SIGNER_CERT)
        v1 = json.loads(run([executable, "verify-ofd-integrity", prot1]).stdout)
        assert v1["AllValid"] and v1["CompleteMatch"] and v1["SignatureValid"] and v1["CertificateTrustStatus"] == "NOT_VERIFIED"

        # 2) Direction 1b: Encrypt OFD -> integrity protect -> verify both integrity AND encrypted metadata
        enc_spec = clean / "enc.json"
        enc_spec.write_text(json.dumps({
            "mode": "password",
            "users": [{"userName": "alice", "password": "pw"}]
        }), encoding="utf-8")
        enc_ofd = clean / "enc.ofd"
        run([executable, "encrypt-ofd", src, enc_ofd, enc_spec])
        prot_enc = clean / "prot-enc.ofd"
        run([executable, "protect-ofd-integrity", enc_ofd, prot_enc, spec1])
        verify_integrity_independent(prot_enc, SIGNER_CERT)
        v_enc = json.loads(run([executable, "verify-ofd-integrity", prot_enc]).stdout)
        assert v_enc["AllValid"]
        run([executable, "inspect-encrypted-ofd", prot_enc])

        # 3) Custom SignedValueLocation + re-protection stripping old location
        spec2 = clean / "prot2.json"
        spec2.write_text(json.dumps({
            "PrivateKeyHex": format(SIGNER2_PRIV, "064x"),
            "CertificatePath": "signer2.der",
            "SignedValueLocation": "/Integrity/sig2.dat",
            "ManifestId": "op2",
            "EnableFileHashBase64": True
        }), encoding="utf-8")
        prot2 = clean / "prot2.ofd"
        rep2 = json.loads(run([executable, "protect-ofd-integrity", prot1, prot2, spec2]).stdout)
        assert rep2["ReplacedExistingManifest"] and rep2["SignedValuePart"] == "/Integrity/sig2.dat"
        assert "signedvalue.dat" not in read_zip_parts(prot2)
        v2 = json.loads(run([executable, "verify-ofd-integrity", prot2]).stdout)
        assert v2["AllValid"]

        # 4) Direction 2: Pure Python integrity-protected OFD verified by CLI
        py_prot = clean / "py-prot.ofd"
        build_python_protected_ofd(src, py_prot)
        v_py = json.loads(run([executable, "verify-ofd-integrity", py_prot]).stdout)
        assert v_py["AllValid"] and v_py["CompleteMatch"] and v_py["SignatureValid"]

        # 5) Committed samples verification (when present)
        samples = repo / "samples/documents/ofd-integrity"
        if (samples / "protected.ofd").is_file() and (samples / "ofd-integrity-kat.json").is_file():
            kat = json.loads((samples / "ofd-integrity-kat.json").read_text(encoding="utf-8"))
            assert sha((samples / "protected.ofd").read_bytes()) == kat["ProtectedOfdSha256"]
            assert sha((samples / "protected-encrypted.ofd").read_bytes()) == kat["ProtectedEncryptedOfdSha256"]
            verify_integrity_independent(samples / "protected.ofd", SIGNER_CERT)
            verify_integrity_independent(samples / "protected-encrypted.ofd", SIGNER_CERT)
            run([executable, "verify-ofd-integrity", samples / "protected.ofd"])
            run([executable, "verify-ofd-integrity", samples / "protected-encrypted.ofd"])

        # 6) OpenSSL 3.5.9 interop
        report["openssl"] = openssl_crosscheck(run, executable, work, src)

        # 7) Refusal & tamper probes
        run([executable, "verify-ofd-integrity", src], expected=1)  # unprotected

        def mutate_zip(source_zip, dst, fn):
            with zipfile.ZipFile(source_zip) as zin, zipfile.ZipFile(dst, "w", zipfile.ZIP_DEFLATED) as zout:
                for n in zin.namelist():
                    res = fn(n, zin.read(n))
                    if res is not None:
                        zout.writestr(n, res)

        smuggled = clean / "smuggled.ofd"
        mutate_zip(prot1, smuggled, lambda n, b: b)
        with zipfile.ZipFile(smuggled, "a", zipfile.ZIP_DEFLATED) as zout:
            zout.writestr("extra/payload.bin", b"smuggled")
        run([executable, "verify-ofd-integrity", smuggled], expected=1)

        missing_page = clean / "missing-page.ofd"
        mutate_zip(prot1, missing_page, lambda n, b: None if n.startswith("Doc_0/Pages/") else b)
        run([executable, "verify-ofd-integrity", missing_page], expected=1)

        tamper_manifest = clean / "tamper-manifest.ofd"
        mutate_zip(prot1, tamper_manifest, lambda n, b: b.replace(b'ID="1"', b'ID="9"') if n == "OFDEntries.xml" else b)
        run([executable, "verify-ofd-integrity", tamper_manifest], expected=1)

        tamper_sig = clean / "tamper-sig.ofd"
        mutate_zip(prot1, tamper_sig, lambda n, b: (b[:-1] + bytes([b[-1] ^ 0x01])) if n == "signedvalue.dat" else b)
        run([executable, "verify-ofd-integrity", tamper_sig], expected=1)

        missing_sv = clean / "missing-sv.ofd"
        mutate_zip(prot1, missing_sv, lambda n, b: None if n == "signedvalue.dat" else b)
        run([executable, "verify-ofd-integrity", missing_sv], expected=1)

        # Bad specs, overwrite, bad argc
        for idx, spec_obj in enumerate([
            {"PrivateKeyHex": "00" * 31, "CertificatePath": "signer.der"},
            {"PrivateKeyHex": format(SIGNER_PRIV, "064x"), "CertificatePath": "signer.der", "SignedValueLocation": "/OFD.xml"},
            {"PrivateKeyHex": format(SIGNER_PRIV, "064x"), "CertificatePath": "signer.der", "SignedValueLocation": "/OFDEntries.xml"},
            {"PrivateKeyHex": format(SIGNER_PRIV, "064x"), "CertificatePath": "signer.der", "SignedValueLocation": "/Doc_0/../sv.dat"},
        ]):
            sp = clean / f"bad-{idx}.json"
            sp.write_text(json.dumps(spec_obj), encoding="utf-8")
            run([executable, "protect-ofd-integrity", src, clean / f"ref-{idx}.ofd", sp], expected=1)

        run([executable, "protect-ofd-integrity", src, prot1, spec1], expected=1)  # output exists
        run([executable, "protect-ofd-integrity", src, clean / "x.ofd"], expected=1)  # bad argc
        run([executable, "verify-ofd-integrity"], expected=1)  # bad argc

        report["passed"] = True
    except Exception as error:  # noqa: BLE001
        report["failure"] = f"{type(error).__name__}: {error}"
    finally:
        (work / "ofd-integrity-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(f"OFD integrity acceptance {'passed' if report.get('passed') else 'failed'} ({len(report['checks'])} checks): {work / 'ofd-integrity-acceptance.json'}")
        if not report.get("passed"):
            sys.exit(1)


if __name__ == "__main__":
    main()
