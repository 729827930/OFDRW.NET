# OFD Document Signing & Validation Samples (Synthetic Fixtures Only)

Generated deterministically by `scripts/acceptance_ofd_document_signing.py --emit-samples` for Increment 303 (`Ofdrw.Tool.OfdDocumentSigning`):

- `source.ofd`: Unsigned OFD document produced by `create-drawing` with an embedded CJK OTF font (`OfdrwTestCJK-Regular.otf`), vector graphics, text and RGB image.
- `seal-v4.der` / `seal-v5.der`: Synthetic SM2-with-SM3 signed SES v4 (`GB/T 38540-2020`) and SES v5 (`GM/T 0031-2025`) electronic seals (`SESeal`).
- `signed-gbt35275.ofd`: Signed OFD carrying a GB/T 35275-2017 `SignedData` digital signature (`s001`).
- `signed-ses-v4.ofd`: Signed OFD carrying an SES v4 electronic seal signature (`s001`).
- `signed-chained-mixed.ofd`: Signed OFD carrying a `Relative` chain of SES v4 (`s001`) followed by SES v5 (`s002`).
- `ofd-document-signing-kat.json`: SHA-256 digests and synthetic DER certificates (with placeholder certificate signatures; `CertificateTrustStatus` is always `NOT_VERIFIED`). Never real private keys, real certificates or real documents.
