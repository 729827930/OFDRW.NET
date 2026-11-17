# SES v1 Read/Write Parity (GM/T 0031-2014) & Pure Managed PKCS#12 (`Pkcs12Tools`)

Increment 307 adds lossless SES v1 DER read/write parity (`SesProperty.Certs`, `SesStructureBuilder.BuildSealV1`/`BuildSignatureV1`), full SES v1 document signing and verification in `OfdDocumentSigning`, and pure managed RFC 7292 / RFC 8018 SM2 PKCS#12 (`.p12`/`.pfx`) export and inspection (`Pkcs12Tools`).

## Implemented Scope

- **SES v1 (GM/T 0031-2014) Read/Write & Signing (`SesStructure`, `SesStructureBuilder`, `OfdDocumentSigning`, `DerWriter`)**:
  - `SesProperty` now preserves optional `IReadOnlyList<byte[]>? Certs` populated during `SesStructure.ParseSeal` / `ParseSignature` so `BuildSealV1(ParseSeal(der))` and `BuildSignatureV1(ParseSignature(der))` round-trip byte-for-byte.
  - Added `DerWriter.UtcTime` (`YYMMDDHHMMSSZ`), `SesStructureBuilder.SealInfoV1`, `TbsV1`, `BuildSealV1`, `BuildSignatureV1`, and CLI `build-ses` v1 dispatch.
  - Added `OfdDocumentSigning.CreateSignedSealV1`, CLI `create-ses-seal` `"Version": 1` support (plus transparent PEM certificate/private-key decoding in `OfdDocumentSigningCommands`), and SES v1 support in `OfdDocumentSigning.Sign` (`Mode: "sesv1"` / auto-detected from v1 seal) & `Validate` (including `VerifySealSignature` and `--trust-anchor`).
- **Pure Managed SM2 PKCS#12 (`src/Ofdrw.Tool/Pkcs12Tools.cs`)**:
  - `Pkcs12Tools.ExportSm2Pkcs12(...)` exports standard PBES2 (`PBKDF2-HMAC-SHA256` + `AES-256-CBC`) shrouded SM2 PKCS#8 key bag + encrypted `certBag` chain + `friendlyName` + `localKeyId` + `HMAC-SHA256` RFC 7292 `MacData` entirely in managed code (zero Windows CNG / OS certificate store access).
  - `Pkcs12Tools.LoadSm2Pkcs12(...)` verifies `MacData`, decrypts PBES2 (`AES-128/192/256-CBC` with `PBKDF2-HMAC-SHA1/256/384/512`) and legacy `pbeWithSHAAnd3-KeyTripleDES-CBC`, and returns private key scalar, leaf certificate matched by `localKeyId` / public key, and chain.
  - CLI commands `export-sm2-p12` and `inspect-sm2-p12`.
