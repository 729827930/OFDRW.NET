# GB/T 35275 SignedData read-only structure samples

`signed-data-kat.der` (482 bytes) and `signed-data-multi.der` (780 bytes) are synthetic GB/T 35275-2017
`SignedData` / `ContentInfo` DER fixtures independently re-derived from the specification by
`scripts/acceptance_signed_data.py` (a pure-Python DER encoder/walker, not the C# implementation).
`signed-data-kat.json` records the parsed model: `Fields` is the independent field-by-field re-derivation
that the published CLI must match exactly. The certificate is the reviewed synthetic `../x509-cert/cert-v3.der`
(221 bytes, SHA-256 `9f1e2b4f…`, issuer `C=CN+O=测试CA+CN=测试根CA`, serial `0102030405`). The encapsulated
`contentInfo` content is a **synthetic 32-byte placeholder** (SHA-256 of a fixed string, standing in for the
SM3 hash of a signed original — **not a real SM3 digest**), and the `encryptedDigest` is a **synthetic
`SM2Signature`-shaped** `SEQUENCE { r INTEGER, s INTEGER }` (70 bytes — **not a real signature**). No real
`SignedValue`, certificate, private key or document is included, and nothing here verifies a signature,
builds a trust chain, or evaluates CRL/OCSP status.

The whole model is marked `CryptographicStatus = "NOT_VERIFIED"`: this is a **read-only structure layer** —
it performs no signature verification, no certificate chain/trust/CRL/OCSP validation, no decryption and no
private-key handling. Those belong to the signing container and the SM2/X.509 primitives (see
`docs/SIGNED-DATA-STRUCTURE.md`, `docs/SM2-SIGNATURE.md`, `docs/X509-CERTIFICATE.md`).

Inspect with the published CLI:

```
Ofdrw.Cli inspect-signed-data signed-data-kat.der
Ofdrw.Cli inspect-signed-data signed-data-multi.der
```

`inspect-signed-data` reads a DER file and reports the outer `ContentInfo` envelope (`ContentType`,
`ContentTypeName`, `IsGmOid`), the `SignedData` `Version` and `DigestAlgorithms`, the inner `ContentInfo`
(`ContentType`/`ContentBytes`/`ContentSha256`/`ContentHex`), the opaque `Certificates`/`Crls` (count plus
per-item byte length and SHA-256), and each `SignerInfo` (`Version`, issuer distinguished name and RDN count,
`SerialNumber`, digest and signature algorithm identifiers, opaque `EncryptedDigest` length/SHA-256/hex, and
authenticated/unauthenticated attribute presence and count). Because GB/T 35275 is structurally identical to
PKCS#7/CMS, the parser accepts both the GM OIDs (`signedData 1.2.156.10197.6.1.4.2.2`,
`data 1.2.156.10197.6.1.4.2.1`) and the standard PKCS#7 OIDs (`signedData 1.2.840.113549.1.7.2`,
`data 1.2.840.113549.1.7.1`); `IsGmOid` distinguishes them. Every report states in `Scope` that it is the
GB/T 35275 SignedData/ContentInfo read-only structure layer, **not** the OFD document signature/encryption
container, a verification primitive, or certificate trust evaluation.

The CLI refuses malformed DER, a wrong outer/inner `contentType`, a missing `[0]` content, `version != 1`,
out-of-order or missing `signerInfos`, a `signerInfos`/`digestAlgorithms` that is not a SET, a non-SEQUENCE
certificate/CRL element, a `SignerInfo` missing required fields or with an unexpected trailing tag, trailing
bytes, indefinite/high-tag-number/non-minimal length forms, and any count or byte budget overrun — all with
exit code 1. `scripts/acceptance_signed_data.py` re-derives every report field with an independent Python DER
encoder/walker and requires exact JSON equality, re-checks the committed model, cross-checks a multi-signer
fixture (authenticated + unauthenticated attributes and a CRL) and a no-certificate variant, and — when
OpenSSL 3.x is available — cross-verifies against a real OpenSSL CMS `SignedData` (`req -x509` synthetic
RSA key/cert + `cms -sign -md sha256 -nodetach`, i.e. encapsulated/attached content as the parser requires):
the CLI parses the PKCS#7/OID CMS and every field matches the independent Python extraction, and
`openssl asn1parse` independently walks the GM fixture.