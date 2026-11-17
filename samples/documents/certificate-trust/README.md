# SM2 X.509 Certificate Trust, PEM & CRL Samples (Synthetic Fixtures Only)

Generated deterministically by `scripts/acceptance_certificate_trust.py --emit-samples` for Increment 305 (`Ofdrw.Tool.PemLoader` and `Ofdrw.Tool.OfdCertificateTrust`):

- `root-ca.pem`: Self-signed synthetic SM2 Root CA X.509 v3 certificate (`BasicConstraints: CA=TRUE, pathLen=1`, `KeyUsage: keyCertSign, cRLSign`).
- `intermediate-ca.pem`: Intermediate SM2 CA certificate signed by `root-ca.pem` (`BasicConstraints: CA=TRUE, pathLen=0`).
- `leaf-signer.pem`: Leaf document-signer X.509 v3 certificate signed by `intermediate-ca.pem` (`KeyUsage: digitalSignature`).
- `revoked.crl`: Offline X.509 v2 CRL signed by `intermediate-ca.pem` revoking serial `0x77` (not `leaf-signer.pem`).
- `signed-trusted.ofd` / `integrity-trusted.ofd`: Sample OFDs signed/protected by `leaf-signer.pem`, verifying to `CertificateTrustStatus: "VERIFIED"` when evaluated at `2026-11-17T12:00:00Z` with `--trust-anchor=root-ca.pem --intermediate=intermediate-ca.pem`.
- `certificate-trust-kat.json`: SHA-256 digests (never real private keys, real certificates, or OS trust store entries).
