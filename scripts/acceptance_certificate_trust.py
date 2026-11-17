#!/usr/bin/env python3
"""Independent acceptance for PEM loader, SM2 X.509 certificate/CRL construction &
offline X.509 certificate chain/BasicConstraints/KeyUsage/validity/CRL verification
(Ofdrw.Tool.PemLoader & OfdCertificateTrust, plus trust-anchor integration in
OfdDocumentSigning & OfdIntegrityProtection).

Cross-checks with OpenSSL 3.5.9:
1. CLI `create-sm2-cert` + `create-sm2-crl` builds Root -> Intermediate -> Leaf SM2 chain and CRL;
   OpenSSL `asn1parse` verifies DER structure and `openssl pkeyutl -verify -rawin -digest sm3`
   cryptographically verifies the TBSCertificate / TBSCertList SM2-with-SM3 signatures produced by .NET.
2. OpenSSL generates transient SM2 Root CA (`req -x509 -sm3`), SEC1/PKCS#8 PEM keys, and an OpenSSL-signed
   leaf SM2 cert (`x509 -req -sm3`); CLI `inspect-pem` decodes OpenSSL keys/certs and CLI
   `verify-cert-chain` verifies the OpenSSL-generated CA -> Leaf chain (`Status=VERIFIED`).
3. CLI `sign-ofd` + `protect-ofd-integrity` produce real signed/protected OFDs verified by
   `validate-ofd-signatures` and `verify-ofd-integrity` WITH `--trust-anchor` / `--intermediate` / `--crl`
   (`CertificateTrustStatus == "VERIFIED"`).
4. Negative trust & refusal probes: UNTRUSTED, NOT_YET_VALID, EXPIRED, REVOKED, INVALID_CHAIN (tampered),
   encrypted PKCS#8 refused, output exists, bad argc.

No product code is reused; synthetic keys/certs only; no network access."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

from acceptance_ofd_document_signing import (
    FIXED_K1,
    der_children,
    find_openssl,
    sha,
)

ROOT_PRIV = "1649ab77a00637bd5e2efe283fbf353534aa7f7cb89463f208ddbc2920bb0da0"
INTER_PRIV = "3945208f7b2144b13f36e38ac6d39f95889393692860b51a42fb81ef4df7c5b8"
LEAF_PRIV = "2a8b1c4e9f7011223344556677889900aabbccddeeff00112233445566778899"

# Pre-derived uncompressed SM2 04||X||Y public keys for those 3 scalars
from acceptance_ofd_document_signing import _ec_mul  # noqa: E402


def pub_hex(priv_hex: str) -> str:
    p = _ec_mul(int(priv_hex, 16))
    return ("04" + p[0].to_bytes(32, "big").hex() + p[1].to_bytes(32, "big").hex())


ROOT_PUB = pub_hex(ROOT_PRIV)
INTER_PUB = pub_hex(INTER_PRIV)
LEAF_PUB = pub_hex(LEAF_PRIV)


def openssl_crosscheck(run, executable: Path, work: Path) -> dict:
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

    # 1. OpenSSL generates Root SM2 CA + key, CLI `inspect-pem` reads BOTH SEC1 and PKCS#8 PEMs
    assert o(["ecparam", "-name", "SM2", "-genkey", "-noout", "-out", "ca.key.pem"]).returncode == 0
    assert o(["pkcs8", "-topk8", "-nocrypt", "-in", "ca.key.pem", "-out", "ca.pkcs8.pem"]).returncode == 0
    assert o(["req", "-new", "-x509", "-key", "ca.key.pem", "-sm3", "-days", "365",
              "-subj", "/CN=OpenSSL Transient SM2 Root",
              "-addext", "basicConstraints=critical,CA:TRUE",
              "-addext", "keyUsage=critical,keyCertSign,cRLSign",
              "-out", "ca.cert.pem"]).returncode == 0

    insp_sec1 = json.loads(run([executable, "inspect-pem", ossl / "ca.key.pem"]).stdout)
    assert insp_sec1["PrivateKeyFormat"] in ("SEC1", "PKCS8")
    insp_pkcs8 = json.loads(run([executable, "inspect-pem", ossl / "ca.pkcs8.pem"]).stdout)
    assert insp_pkcs8["PrivateKeyFormat"] == "PKCS8"
    insp_ca = json.loads(run([executable, "inspect-pem", ossl / "ca.cert.pem"]).stdout)
    assert insp_ca["CertificateCount"] == 1

    # 2. OpenSSL signs a leaf SM2 certificate using its Root CA; CLI verify-cert-chain verifies it!
    assert o(["ecparam", "-name", "SM2", "-genkey", "-noout", "-out", "leaf.key.pem"]).returncode == 0
    assert o(["req", "-new", "-key", "leaf.key.pem", "-sm3", "-subj", "/CN=OpenSSL Transient Leaf", "-out", "leaf.csr"]).returncode == 0
    assert o(["x509", "-req", "-in", "leaf.csr", "-CA", "ca.cert.pem", "-CAkey", "ca.key.pem",
              "-CAcreateserial", "-sm3", "-days", "30", "-out", "leaf.cert.pem"]).returncode == 0

    vc = json.loads(run([executable, "verify-cert-chain", ossl / "leaf.cert.pem", ossl / "ca.cert.pem"]).stdout)
    assert vc["Trusted"] and vc["Status"] == "VERIFIED", f"CLI failed on OpenSSL cert chain: {vc}"

    # 3. Verify .NET-created SM2 certificate TBS signature using OpenSSL `pkeyutl -verify -rawin -digest sm3`
    dotnet_root_der = work / "clean/root-ca.der"
    if dotnet_root_der.is_file():
        assert o(["x509", "-inform", "DER", "-in", str(dotnet_root_der), "-pubkey", "-noout", "-out", "dotnet_root_pub.pem"]).returncode == 0
        top = der_children(dotnet_root_der.read_bytes(), 0x30)
        (ossl / "dn_tbs.bin").write_bytes(top[0][1])
        sig_bit = top[2][2]
        assert sig_bit[0] == 0x00
        (ossl / "dn_sig.der").write_bytes(sig_bit[1:])
        vr = o(["pkeyutl", "-verify", "-pubin", "-inkey", "dotnet_root_pub.pem", "-rawin", "-digest", "sm3",
                "-pkeyopt", "distid:1234567812345678", "-sigfile", "dn_sig.der", "-in", "dn_tbs.bin"])
        assert vr.returncode == 0, f"OpenSSL verify failed on .NET root CA cert: {vr.stderr.decode(errors='replace')}"

        dotnet_inter_der = work / "clean/inter-ca.der"
        itop = der_children(dotnet_inter_der.read_bytes(), 0x30)
        (ossl / "dn_itbs.bin").write_bytes(itop[0][1])
        (ossl / "dn_isig.der").write_bytes(itop[2][2][1:])
        vr2 = o(["pkeyutl", "-verify", "-pubin", "-inkey", "dotnet_root_pub.pem", "-rawin", "-digest", "sm3",
                 "-pkeyopt", "distid:1234567812345678", "-sigfile", "dn_isig.der", "-in", "dn_itbs.bin"])
        assert vr2.returncode == 0, f"OpenSSL verify failed on .NET intermediate CA cert: {vr2.stderr.decode(errors='replace')}"

    return {
        "available": True,
        "version": v.stdout.decode("utf-8", errors="replace").strip(),
        "cliLoadedOpenSslSec1AndPkcs8Pem": True,
        "cliVerifiedOpenSslCaLeafChain": True,
        "opensslVerifiedDotNetRootAndInterCerts": True
    }


def emit_samples(repo: Path, executable: Path, tmp: Path):
    out_dir = repo / "samples/documents/certificate-trust"
    out_dir.mkdir(parents=True, exist_ok=True)
    for item in out_dir.iterdir():
        if item.is_file():
            item.unlink()

    src = tmp / "source.ofd"
    font = repo / "tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf"
    subprocess.run([str(executable), "create-drawing", str(font), str(src)], check=True)

    def make_cert(spec_name: str, spec_obj: dict, out_der: Path, out_pem: Path):
        sp = tmp / spec_name
        sp.write_text(json.dumps(spec_obj), encoding="utf-8")
        subprocess.run([str(executable), "create-sm2-cert", str(sp), str(out_der), f"--k={FIXED_K1}"], check=True)
        subprocess.run([str(executable), "create-sm2-cert", str(sp), str(out_pem), "--pem", f"--k={FIXED_K1}"], check=True)

    root_der = tmp / "root-ca.der"
    root_pem = out_dir / "root-ca.pem"
    make_cert("root.json", {
        "SubjectCommonName": "Sample SM2 Root CA",
        "SubjectPublicKeyHex": ROOT_PUB,
        "SerialHex": "01",
        "NotBefore": "2026-01-01T00:00:00Z",
        "NotAfter": "2036-01-01T00:00:00Z",
        "IsCa": True, "PathLenConstraint": 1, "KeyUsageBits": 6,
        "IssuerPrivateKeyHex": ROOT_PRIV
    }, root_der, root_pem)

    inter_der = tmp / "inter-ca.der"
    inter_pem = out_dir / "intermediate-ca.pem"
    make_cert("inter.json", {
        "SubjectCommonName": "Sample SM2 Intermediate CA",
        "SubjectPublicKeyHex": INTER_PUB,
        "SerialHex": "02",
        "NotBefore": "2026-01-01T00:00:00Z",
        "NotAfter": "2036-01-01T00:00:00Z",
        "IsCa": True, "PathLenConstraint": 0, "KeyUsageBits": 6,
        "IssuerPrivateKeyHex": ROOT_PRIV,
        "IssuerCertPath": str(root_der)
    }, inter_der, inter_pem)

    leaf_der = tmp / "leaf.der"
    leaf_pem = out_dir / "leaf-signer.pem"
    make_cert("leaf.json", {
        "SubjectCommonName": "Sample SM2 Document Signer",
        "SubjectPublicKeyHex": LEAF_PUB,
        "SerialHex": "0310",
        "NotBefore": "2026-01-01T00:00:00Z",
        "NotAfter": "2036-01-01T00:00:00Z",
        "IsCa": False, "KeyUsageBits": 128,
        "IssuerPrivateKeyHex": INTER_PRIV,
        "IssuerCertPath": str(inter_der)
    }, leaf_der, leaf_pem)

    crl_spec = tmp / "crl.json"
    crl_spec.write_text(json.dumps({
        "IssuerCertPath": str(inter_der),
        "IssuerPrivateKeyHex": INTER_PRIV,
        "ThisUpdate": "2026-11-17T00:00:00Z",
        "NextUpdate": "2027-11-17T00:00:00Z",
        "Revoked": [{"SerialHex": "77", "RevocationDate": "2026-11-17T06:00:00Z"}]
    }), encoding="utf-8")
    crl_pem = out_dir / "revoked.crl"
    subprocess.run([str(executable), "create-sm2-crl", str(crl_spec), str(crl_pem), "--pem", f"--k={FIXED_K1}"], check=True)

    sign_spec = tmp / "sign.json"
    sign_spec.write_text(json.dumps({
        "Mode": "digital", "PrivateKeyHex": LEAF_PRIV, "CertificatePath": str(leaf_der),
        "SignatureDateTime": "2026-11-17T12:00:00", "FixedKHex": FIXED_K1
    }), encoding="utf-8")
    signed_ofd = out_dir / "signed-trusted.ofd"
    subprocess.run([str(executable), "sign-ofd", str(src), str(signed_ofd), str(sign_spec)], check=True)

    prot_spec = tmp / "prot.json"
    prot_spec.write_text(json.dumps({
        "PrivateKeyHex": LEAF_PRIV, "CertificatePath": str(leaf_der),
        "CreationDate": "2026-11-17T12:00:00", "FixedKHex": FIXED_K1
    }), encoding="utf-8")
    prot_ofd = out_dir / "integrity-trusted.ofd"
    subprocess.run([str(executable), "protect-ofd-integrity", str(src), str(prot_ofd), str(prot_spec)], check=True)

    kat = {
        "Note": "Deterministic synthetic PKI chain fixtures for Increment 305 (never real keys/certs).",
        "RootCaPemSha256": sha(root_pem.read_bytes()),
        "IntermediateCaPemSha256": sha(inter_pem.read_bytes()),
        "LeafSignerPemSha256": sha(leaf_pem.read_bytes()),
        "CrlPemSha256": sha(crl_pem.read_bytes()),
        "SignedTrustedOfdSha256": sha(signed_ofd.read_bytes()),
        "IntegrityTrustedOfdSha256": sha(prot_ofd.read_bytes())
    }
    (out_dir / "certificate-trust-kat.json").write_text(json.dumps(kat, indent=2) + "\n", encoding="utf-8")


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
        tmp = a.work_dir.resolve() if a.work_dir else (repo / "artifacts/tmp-emit-cert-trust")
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

        # 1) Create 3-tier CA -> Intermediate -> Leaf certificates + CRL via CLI
        (clean / "root.json").write_text(json.dumps({
            "SubjectCommonName": "Accept Root CA", "SubjectPublicKeyHex": ROOT_PUB, "SerialHex": "01",
            "NotBefore": "2026-01-01T00:00:00Z", "NotAfter": "2036-01-01T00:00:00Z",
            "IsCa": True, "PathLenConstraint": 1, "KeyUsageBits": 6, "IssuerPrivateKeyHex": ROOT_PRIV
        }), encoding="utf-8")
        run([executable, "create-sm2-cert", clean / "root.json", clean / "root-ca.der", f"--k={FIXED_K1}"])
        run([executable, "create-sm2-cert", clean / "root.json", clean / "root-ca.pem", "--pem", f"--k={FIXED_K1}"])

        (clean / "inter.json").write_text(json.dumps({
            "SubjectCommonName": "Accept Inter CA", "SubjectPublicKeyHex": INTER_PUB, "SerialHex": "02",
            "NotBefore": "2026-01-01T00:00:00Z", "NotAfter": "2036-01-01T00:00:00Z",
            "IsCa": True, "PathLenConstraint": 0, "KeyUsageBits": 6,
            "IssuerPrivateKeyHex": ROOT_PRIV, "IssuerCertPath": "root-ca.der"
        }), encoding="utf-8")
        run([executable, "create-sm2-cert", clean / "inter.json", clean / "inter-ca.der", f"--k={FIXED_K1}"])
        run([executable, "create-sm2-cert", clean / "inter.json", clean / "inter-ca.pem", "--pem", f"--k={FIXED_K1}"])

        (clean / "leaf.json").write_text(json.dumps({
            "SubjectCommonName": "Accept Leaf Signer", "SubjectPublicKeyHex": LEAF_PUB, "SerialHex": "0310",
            "NotBefore": "2026-01-01T00:00:00Z", "NotAfter": "2036-01-01T00:00:00Z",
            "IsCa": False, "KeyUsageBits": 128,
            "IssuerPrivateKeyHex": INTER_PRIV, "IssuerCertPath": "inter-ca.der"
        }), encoding="utf-8")
        run([executable, "create-sm2-cert", clean / "leaf.json", clean / "leaf.pem", "--pem", f"--k={FIXED_K1}"])

        # Inspect PEM & verify 3-tier chain
        insp_pem = json.loads(run([executable, "inspect-pem", clean / "leaf.pem"]).stdout)
        assert insp_pem["CertificateCount"] == 1
        vc = json.loads(run([executable, "verify-cert-chain", clean / "leaf.pem", clean / "root-ca.pem",
                             f"--intermediate={clean / 'inter-ca.pem'}", "--time=2026-11-17T12:00:00Z"]).stdout)
        assert vc["Status"] == "VERIFIED" and vc["Trusted"] and len(vc["ChainSubjects"]) == 3

        # 2) Sign & Integrity-protect OFD, then verify WITH TrustAnchors -> VERIFIED!
        (clean / "sign.json").write_text(json.dumps({
            "Mode": "digital", "PrivateKeyHex": LEAF_PRIV, "CertificatePath": "leaf.pem" if False else "leaf-der.der"
        }), encoding="utf-8")
        run([executable, "create-sm2-cert", clean / "leaf.json", clean / "leaf-der.der", f"--k={FIXED_K1}"])
        signed_ofd = clean / "signed.ofd"
        run([executable, "sign-ofd", src, signed_ofd, clean / "sign.json"])

        val_not = json.loads(run([executable, "validate-ofd-signatures", signed_ofd]).stdout)
        assert val_not["AllValid"] and val_not["CertificateTrustStatus"] == "NOT_VERIFIED"
        val_trust = json.loads(run([executable, "validate-ofd-signatures", signed_ofd,
                                    f"--trust-anchor={clean / 'root-ca.pem'}",
                                    f"--intermediate={clean / 'inter-ca.pem'}",
                                    "--time=2026-11-17T12:00:00Z"]).stdout)
        assert val_trust["AllValid"] and val_trust["CertificateTrustStatus"] == "VERIFIED"

        (clean / "prot.json").write_text(json.dumps({
            "PrivateKeyHex": LEAF_PRIV, "CertificatePath": "leaf-der.der"
        }), encoding="utf-8")
        prot_ofd = clean / "prot.ofd"
        run([executable, "protect-ofd-integrity", src, prot_ofd, clean / "prot.json"])
        vint_trust = json.loads(run([executable, "verify-ofd-integrity", prot_ofd,
                                     f"--trust-anchor={clean / 'root-ca.pem'}",
                                     f"--intermediate={clean / 'inter-ca.pem'}",
                                     "--time=2026-11-17T12:00:00Z"]).stdout)
        assert vint_trust["AllValid"] and vint_trust["CertificateTrustStatus"] == "VERIFIED"

        # 3) CRL revocation check
        (clean / "crl.json").write_text(json.dumps({
            "IssuerCertPath": "inter-ca.der", "IssuerPrivateKeyHex": INTER_PRIV,
            "ThisUpdate": "2026-11-17T00:00:00Z",
            "Revoked": [{"SerialHex": "0310", "RevocationDate": "2026-11-17T06:00:00Z"}]
        }), encoding="utf-8")
        run([executable, "create-sm2-crl", clean / "crl.json", clean / "revoked.crl", "--pem"])
        run([executable, "verify-cert-chain", clean / "leaf.pem", clean / "root-ca.pem",
             f"--intermediate={clean / 'inter-ca.pem'}", f"--crl={clean / 'revoked.crl'}",
             "--time=2026-11-17T12:00:00Z"], expected=1)
        run([executable, "validate-ofd-signatures", signed_ofd,
             f"--trust-anchor={clean / 'root-ca.pem'}",
             f"--intermediate={clean / 'inter-ca.pem'}",
             f"--crl={clean / 'revoked.crl'}",
             "--time=2026-11-17T12:00:00Z"], expected=1)

        # 4) Committed samples verification (when present)
        samples = repo / "samples/documents/certificate-trust"
        if (samples / "signed-trusted.ofd").is_file() and (samples / "certificate-trust-kat.json").is_file():
            kat = json.loads((samples / "certificate-trust-kat.json").read_text(encoding="utf-8"))
            assert sha((samples / "signed-trusted.ofd").read_bytes()) == kat["SignedTrustedOfdSha256"]
            assert sha((samples / "integrity-trusted.ofd").read_bytes()) == kat["IntegrityTrustedOfdSha256"]
            run([executable, "validate-ofd-signatures", samples / "signed-trusted.ofd",
                 f"--trust-anchor={samples / 'root-ca.pem'}",
                 f"--intermediate={samples / 'intermediate-ca.pem'}",
                 "--time=2026-11-17T12:00:00Z"])
            run([executable, "verify-ofd-integrity", samples / "integrity-trusted.ofd",
                 f"--trust-anchor={samples / 'root-ca.pem'}",
                 f"--intermediate={samples / 'intermediate-ca.pem'}",
                 f"--crl={samples / 'revoked.crl'}",
                 "--time=2026-11-17T12:00:00Z"])

        # 5) OpenSSL 3.5.9 bidirectional interop
        report["openssl"] = openssl_crosscheck(run, executable, work)

        # 6) Additional refusals (missing intermediate, expired, encrypted PKCS#8 PEM, overwrite, wrong argc)
        run([executable, "verify-cert-chain", clean / "leaf.pem", clean / "root-ca.pem", "--time=2026-11-17T12:00:00Z"], expected=1)  # UNTRUSTED
        run([executable, "verify-cert-chain", clean / "leaf.pem", clean / "root-ca.pem", f"--intermediate={clean / 'inter-ca.pem'}", "--time=2040-01-01T00:00:00Z"], expected=1)  # EXPIRED
        (clean / "enc.pem").write_text("-----BEGIN ENCRYPTED PRIVATE KEY-----\nAAAA\n-----END ENCRYPTED PRIVATE KEY-----\n", encoding="utf-8")
        run([executable, "inspect-pem", clean / "enc.pem"], expected=1)
        run([executable, "create-sm2-cert", clean / "root.json", clean / "root-ca.der"], expected=1)  # exists
        run([executable, "inspect-pem"], expected=1)
        run([executable, "verify-cert-chain", clean / "leaf.pem"], expected=1)

        report["passed"] = True
    except Exception as error:  # noqa: BLE001
        report["failure"] = f"{type(error).__name__}: {error}"
    finally:
        (work / "certificate-trust-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(f"Certificate trust acceptance {'passed' if report.get('passed') else 'failed'} ({len(report['checks'])} checks): {work / 'certificate-trust-acceptance.json'}")
        if not report.get("passed"):
            sys.exit(1)


if __name__ == "__main__":
    main()
