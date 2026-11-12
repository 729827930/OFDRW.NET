# GB/T 35275 SignedData builder (write-path) samples

`build-kat.der` (482 bytes) and `build-multi.der` (952 bytes) are synthetic GB/T 35275-2017 `SignedData` /
`ContentInfo` DER fixtures independently re-derived from the specification by
`scripts/acceptance_signed_data_builder.py` (a pure-Python DER encoder/walker, not the C# implementation).
`signed-data-builder-kat.json` records the parsed model: `Kat.Fields` / `Multi.Fields` are the independent
field-by-field re-derivations that the published CLI must match exactly.

**Headline cross-check:** `build-kat.der` is **byte-for-byte identical** to the committed read-only
`../signed-data/signed-data-kat.der` (SHA-256 `4243fef5ae2958ba3321c363712d7fb520457cea465e4a1737978686946471bf`).
Feeding the 293 synthetic inputs to the C# `SignedDataBuilder` reproduces the independently Python-derived
293 fixture exactly, and the published `build-signed-data` CLI reproduces the same bytes end-to-end.
`build-multi.der` is the independent Python re-derivation of the multi-signer builder shape (two signers
`cert-v3` + `cert-v1` plus one extra `cert-v3`, no attributes/CRLs); the C# multi-signer builder is
byte-verified against an independent encoder in `SignedDataBuilderTests`.

The certificates are the reviewed synthetic `../x509-cert/cert-v3.der` (221 bytes, SHA-256 `9f1e2b4f…`,
issuer `C=CN+O=测试CA+CN=测试根CA`, serial `0102030405`) and `../x509-cert/cert-v1.der` (126 bytes, SHA-256
`4e5c4543…`, issuer `CN=T`, serial `01`). The encapsulated `contentInfo` content is a **synthetic 32-byte
placeholder** (SHA-256 of a fixed string, standing in for the SM3 hash of a signed original — **not a real
SM3 digest**), and each `encryptedDigest` is a **synthetic `SM2Signature`-shaped** `SEQUENCE { r INTEGER,
s INTEGER }` (70 bytes — **not a real signature**). No real `SignedValue`, certificate, private key or
document is included, and nothing here signs, verifies, hashes, encrypts, builds a trust chain, or evaluates
CRL/OCSP status.

The whole model is marked `CryptographicStatus = "NOT_VERIFIED"`: this is a **write-path structure layer** —
it assembles opaque bytes into a DER envelope and performs no cryptography and no private-key handling.
Those belong to the signing container and the SM2/X.509 primitives (see `docs/SIGNED-DATA-BUILDER.md`,
`docs/SIGNED-DATA-STRUCTURE.md`, `docs/SM2-SIGNATURE.md`, `docs/X509-CERTIFICATE.md`).

Build and inspect with the published CLI:

```
Ofdrw.Cli build-signed-data plaintext.bin signature.der cert-v3.der out.der
Ofdrw.Cli inspect-signed-data out.der
```

`build-signed-data <plaintextFile> <signatureFile> <certFile> [outFile.der]` reads three bounded input files
(each ≤ 1 MiB), assembles the single-signer GM `SignedData` envelope, parses it back, rebuilds from the parsed
content/signature/certificate and reports `RoundTripMatches`. The report (`Kind = "SignedDataBuild"`) states the
input byte lengths and SHA-256s, the full `Der` hex / `DerBytes` / `DerSha256`, `RoundTripMatches`, the outer
`ContentType` / `IsGmOid`, `Version`, `CertificateCount`, `SignerCount`, the issuer distinguished name and
`SerialNumber`, and `OutputFile` (null when no output path is given). When `outFile.der` is supplied it is
created with `FileMode.CreateNew` (an existing file is refused, never overwritten). Exit code is 0 when the
round trip matches, else 1. The write path emits **fixed GM OIDs only** (`signedData 1.2.156.10197.6.1.4.2.2`,
`data 1.2.156.10197.6.1.4.2.1`, `sm3 1.2.156.10197.1.401`, `sm2Sign 1.2.156.10197.1.301.1`), version 1,
attached content, certificates as `[0] IMPLICIT SET`, one `SignerInfo` per signer, no CRLs and no attributes;
SET elements are emitted in insertion order (matching upstream BouncyCastle `DERSet`, which does not auto-sort).
The multi-signer / extra-certificate library overload is covered by `SignedDataBuilderTests`, not the CLI.
Every report states in `Scope` that it is the GB/T 35275 SignedData write-path structure layer, **not** the OFD
document signature container, a signing/verification primitive, or certificate trust evaluation.

The builder refuses empty plaintext/signature/certificate, an empty signer list, malformed/truncated/oversized
certificates (each must pass the bounded X.509 parse to extract issuer/serial), and any count or byte budget
overrun — all with a non-zero exit. `scripts/acceptance_signed_data_builder.py` re-derives the build output with
an independent Python DER encoder and requires byte equality against both the independent re-derivation and the
committed KAT, compares ~20 report fields, parses the result back through `inspect-signed-data` with exact JSON
equality, re-checks the committed builder samples, cross-checks the multi-signer fixture (2 signers / 3 certs /
0 CRLs / no attributes), and — when OpenSSL 3.x is available — independently walks the built, multi-signer and
embedded-certificate DER with `openssl asn1parse` to confirm well-formedness (not cryptographic validity), plus
8 refusal probes (empty plaintext/signature/certificate, malformed certificate, truncated certificate, oversized
plaintext, wrong argument count, existing output file).