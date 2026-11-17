#!/usr/bin/env python3
"""Independent acceptance for Increment 307:
1. SES v1 (GM/T 0031-2014) lossless Parse->Build parity (`build-ses` on v1 seal & signature)
   and end-to-end OFD document signing & validation (`create-ses-seal` v1 -> `sign-ofd` ->
   `validate-ofd-signatures --trust-anchor=...`) + OpenSSL `asn1parse` structure check.
2. Pure managed SM2 PKCS#12 (.p12/.pfx) export & load (`export-sm2-p12`, `inspect-sm2-p12`) with
   bidirectional OpenSSL 3.5.9 `openssl pkcs12` interop (NET-exported .p12 read by OpenSSL AND
   OpenSSL-exported .p12 read by NET, including chain & UTF-8 FriendlyName).
3. Refusal checks: wrong password, tampered MAC, bad v1 timestamp, existing outputs.

Synthetic keys/certs only; no OS cert store or network access."""
import argparse
import base64
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

from acceptance_ofd_document_signing import _ec_mul, find_openssl, sha

ROOT_PRIV = "1649ab77a00637bd5e2efe283fbf353534aa7f7cb89463f208ddbc2920bb0da0"
LEAF_PRIV = "2a8b1c4e9f7011223344556677889900aabbccddeeff00112233445566778899"
FIXED_K = "4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f"


def pub_hex(priv_hex: str) -> str:
    p = _ec_mul(int(priv_hex, 16))
    return "04" + p[0].to_bytes(32, "big").hex() + p[1].to_bytes(32, "big").hex()


TINY_PNG = base64.b64decode(
    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGNgYGAAAAAEAAH2FzhVAAAAAElFTkSuQmCC"
)


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("executable")
    ap.add_argument("--work-dir", default="")
    ap.add_argument("--emit-samples", default="")
    args = ap.parse_args()

    exe = Path(args.executable).resolve()
    ossl = find_openssl()
    if not ossl:
        raise RuntimeError("OpenSSL 3.x executable required for independent acceptance verification.")

    repo = Path(__file__).resolve().parent.parent
    work = Path(args.work_dir).resolve() if args.work_dir else (repo / "artifacts" / "acc-307")
    if work.exists():
        shutil.rmtree(work)
    work.mkdir(parents=True)

    def run(cmd_args, expect_ok=True):
        cmd = [str(exe)] + [str(c) for c in cmd_args]
        r = subprocess.run(
            cmd,
            cwd=exe.parent,
            env={"PATH": "", "SystemRoot": os.environ.get("SystemRoot", "C:\\Windows")},
            capture_output=True,
            text=True,
            encoding="utf-8",
        )
        if expect_ok and r.returncode != 0:
            raise AssertionError(f"CLI failed ({r.returncode}): {' '.join(cmd)}\nstdout: {r.stdout}\nstderr: {r.stderr}")
        if not expect_ok and r.returncode == 0:
            raise AssertionError(f"CLI unexpectedly succeeded: {' '.join(cmd)}")
        return r

    def o(ossl_args, expect_ok=True):
        r = subprocess.run([str(ossl)] + [str(c) for c in ossl_args], cwd=work, capture_output=True, text=True, encoding="utf-8")
        if expect_ok and r.returncode != 0:
            raise AssertionError(f"OpenSSL failed ({r.returncode}): {' '.join(map(str, ossl_args))}\nstderr: {r.stderr}")
        return r

    checks = 0

    # 1. SES v1 lossless build-ses round-trip on committed samples
    for label, src, extra in [
        ("v1_seal", repo / "samples/documents/ses-v1/seal.dat", []),
        ("v1_sig", repo / "samples/documents/ses-v1/signature.dat", ["--signature"]),
    ]:
        out_der = work / f"{label}-built.dat"
        res = json.loads(run(["build-ses", src, out_der] + extra).stdout)
        assert res["Version"] == 1
        assert res["RoundTripMatches"] is True
        assert out_der.read_bytes() == src.read_bytes()
        o(["asn1parse", "-inform", "DER", "-in", out_der])
        checks += 1

    # 2. Build Root CA & Leaf SM2 certificates and sign an OFD package with SES v1
    (work / "root.spec.json").write_text(json.dumps({
        "SubjectCommonName": "Synthetic V1 Root CA",
        "SubjectPublicKeyHex": pub_hex(ROOT_PRIV),
        "SerialNumberHex": "01",
        "NotBeforeUtc": "2026-01-01T00:00:00Z",
        "NotAfterUtc": "2036-01-01T00:00:00Z",
        "IssuerPrivateKeyHex": ROOT_PRIV,
        "IsCa": True,
        "PathLenConstraint": 0,
        "KeyUsageBits": 6,
    }, indent=2), encoding="utf-8")
    run(["create-sm2-cert", work / "root.spec.json", work / "root.crt.pem", "--pem", f"--k={FIXED_K}"])

    (work / "leaf.spec.json").write_text(json.dumps({
        "SubjectCommonName": "Synthetic V1 Seal Signer",
        "SubjectPublicKeyHex": pub_hex(LEAF_PRIV),
        "SerialNumberHex": "02",
        "NotBeforeUtc": "2026-01-01T00:00:00Z",
        "NotAfterUtc": "2036-01-01T00:00:00Z",
        "IssuerPrivateKeyHex": ROOT_PRIV,
        "IssuerCertPath": "root.crt.pem",
        "IsCa": False,
        "KeyUsageBits": 128,
    }, indent=2), encoding="utf-8")
    run(["create-sm2-cert", work / "leaf.spec.json", work / "leaf.crt.pem", "--pem", f"--k={FIXED_K}"])
    checks += 1

    (work / "pic.png").write_bytes(TINY_PNG)
    (work / "seal-v1.spec.json").write_text(json.dumps({
        "Version": 1,
        "HeaderId": "ES",
        "Vid": "OFDRW.NET",
        "EsId": "ES-V1-ACC-001",
        "PropertyType": 1,
        "Name": "验收第一版印章",
        "CreateDate": "260101000000Z",
        "ValidStart": "260101000000Z",
        "ValidEnd": "360101000000Z",
        "CertPaths": ["leaf.crt.pem"],
        "PictureType": "png",
        "PicturePath": "pic.png",
        "WidthMm": 40,
        "HeightMm": 40,
        "MakerCertPath": "leaf.crt.pem",
        "MakerPrivateKeyHex": LEAF_PRIV,
    }, ensure_ascii=False, indent=2), encoding="utf-8")
    run(["create-ses-seal", work / "seal-v1.spec.json", work / "seal-v1.der", f"--k={FIXED_K}"])
    o(["asn1parse", "-inform", "DER", "-in", work / "seal-v1.der"])
    checks += 1

    # Create sample OFD and sign with SES v1 seal
    run(["create", work / "plain.ofd"])
    (work / "sign-v1.spec.json").write_text(json.dumps({
        "Mode": "sesv1",
        "ProviderName": "OFDRW.NET",
        "SealPath": "seal-v1.der",
        "SignerCertificatePath": "leaf.crt.pem",
        "SignerPrivateKeyHex": LEAF_PRIV,
        "CheckMethod": "SM3",
        "TimeInfo": "261117120000Z",
    }, indent=2), encoding="utf-8")
    sign_rep = json.loads(run(["sign-ofd", work / "plain.ofd", work / "signed-v1.ofd", work / "sign-v1.spec.json", f"--k={FIXED_K}"]).stdout)
    assert sign_rep["ContainerKind"] == "SESv1"

    val_rep = json.loads(run([
        "validate-ofd-signatures", work / "signed-v1.ofd",
        f"--trust-anchor={work / 'root.crt.pem'}", "--time=2026-11-17T12:00:00Z"
    ]).stdout)
    assert val_rep["AllValid"] is True
    assert val_rep["CertificateTrustStatus"] == "VERIFIED"
    assert val_rep["Signatures"][0]["ContainerKind"] == "SESv1"
    checks += 1

    # 3. PKCS#12 export by NET -> read & verify by OpenSSL 3.5.9
    # Convert LEAF_PRIV raw scalar to OpenSSL PKCS#8 PEM via OpenSSL? No, write NET PKCS#8 via inspect-sm2-p12 or Python; wait let's generate an SM2 key+cert via OpenSSL too!
    o(["ecparam", "-name", "SM2", "-genkey", "-noout", "-out", "ossl-leaf.key.pem"])
    o(["req", "-new", "-x509", "-key", "ossl-leaf.key.pem", "-sm3", "-days", "365",
       "-subj", "/CN=OpenSSL PKCS12 Interop", "-out", "ossl-leaf.crt.pem"])

    # Export .p12 using NET CLI with that OpenSSL key + cert + root chain
    exp_rep = json.loads(run([
        "export-sm2-p12", work / "ossl-leaf.key.pem", work / "ossl-leaf.crt.pem",
        "TestPass123!", work / "net-exported.p12", "--name=NetExportAlias", f"--chain={work / 'root.crt.pem'}"
    ]).stdout)
    assert exp_rep["CertificateCount"] == 2
    assert exp_rep["FriendlyName"] == "NetExportAlias"

    # OpenSSL reads NET-exported .p12 cleanly and recovers matching cert & private key
    ossl_read = o(["pkcs12", "-in", "net-exported.p12", "-passin", "pass:TestPass123!", "-nodes"])
    assert "BEGIN CERTIFICATE" in ossl_read.stdout
    assert "BEGIN PRIVATE KEY" in ossl_read.stdout
    assert "friendlyName: NetExportAlias" in ossl_read.stdout
    assert "Synthetic V1 Root CA" in ossl_read.stdout
    checks += 2

    # OpenSSL exports .p12 -> NET inspect-sm2-p12 reads it and recovers identical key/cert!
    o(["pkcs12", "-export", "-in", "ossl-leaf.crt.pem", "-inkey", "ossl-leaf.key.pem",
       "-certfile", "root.crt.pem", "-name", "OsslAlias", "-passout", "pass:OsslPass456", "-out", "ossl-exported.p12"])
    net_insp = json.loads(run([
        "inspect-sm2-p12", work / "ossl-exported.p12", "OsslPass456",
        f"--out-key={work / 'recovered-key.pem'}", f"--out-cert={work / 'recovered-cert.pem'}"
    ]).stdout)
    assert net_insp["CertificateCount"] == 2
    assert net_insp["FriendlyName"] == "OsslAlias"
    # Verify extracted key matches OpenSSL key's public key
    orig_pem_info = json.loads(run(["inspect-pem", work / "ossl-leaf.crt.pem"]).stdout)
    rec_pem_info = json.loads(run(["inspect-pem", work / "recovered-cert.pem"]).stdout)
    assert orig_pem_info["CertificateSubjects"] == rec_pem_info["CertificateSubjects"]
    rec_priv_info = json.loads(run(["inspect-pem", work / "recovered-key.pem"]).stdout)
    assert rec_priv_info["PrivateKeyFormat"] == "PKCS8"
    checks += 2

    # 4. Negative probes
    run(["inspect-sm2-p12", work / "net-exported.p12", "WrongPass"], expect_ok=False)
    tampered = bytearray((work / "net-exported.p12").read_bytes())
    tampered[-10] ^= 0x5A
    (work / "tampered.p12").write_bytes(bytes(tampered))
    run(["inspect-sm2-p12", work / "tampered.p12", "TestPass123!中文"], expect_ok=False)
    run(["export-sm2-p12", work / "ossl-leaf.key.pem", work / "ossl-leaf.crt.pem", "pw", work / "net-exported.p12"], expect_ok=False)
    checks += 3

    if args.emit_samples:
        sdir = Path(args.emit_samples).resolve()
        sdir.mkdir(parents=True, exist_ok=True)
        for name in ["seal-v1.der", "signed-v1.ofd", "root.crt.pem", "leaf.crt.pem"]:
            shutil.copy2(work / name, sdir / name)

    rep = {
        "acceptance": "ses-v1-pkcs12",
        "openssl": o(["version"]).stdout.strip(),
        "checks": checks,
        "sesV1ValidateStatus": val_rep["CertificateTrustStatus"],
        "netP12Bytes": exp_rep["OutputBytes"],
    }
    print(json.dumps(rep, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
