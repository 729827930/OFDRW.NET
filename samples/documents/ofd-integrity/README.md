# OFD Package Integrity Protection Samples (Synthetic Fixtures Only)

Generated deterministically by `scripts/acceptance_ofd_integrity.py --emit-samples` for Increment 304 (`Ofdrw.Tool.OfdIntegrityProtection`):

- `source.ofd`: Unsigned, unprotected OFD document produced by `create-drawing` (`OfdrwTestCJK-Regular.otf`).
- `protected.ofd`: Plaintext OFD with signed `OFDEntries.xml` manifest (`ofd:DocEntries`) and GB/T 35275 SM2-with-SM3 `SignedData` at `/signedvalue.dat`.
- `protected-encrypted.ofd`: Password-encrypted (`1.1.1`) OFD additionally protected by `OFDEntries.xml` and `/signedvalue.dat` covering the encrypted entries and descriptors.
- `ofd-integrity-kat.json`: Deterministic SHA-256 digests and synthetic DER certificate (`CertificateTrustStatus` is always `NOT_VERIFIED`). Never real private keys, real certificates or real documents.
