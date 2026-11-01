# Signature declarations only — not real signatures

These small self-generated samples reuse the licensed Chinese
[reference-digests source](../reference-digests/README.md); its font/asset licenses
and repository MIT/third-party notices remain applicable. No new font, personal
document, certificate, key, credential or cryptographic signature is included.

source.ofd/source.pdf are the unsigned four-page control. declarations-only.ofd
adds synthetic Sign and default-Seal index entries with missing target files;
empty-index.ofd declares an empty list. selected-report.json is the explicit
SIGNATURE-only result: ERROR presence issues, NOT_VERIFIED, no authenticity claim.
Missing targets intentionally demonstrate that index inspection never follows
BaseLoc or reads a description/SignedValue/certificate. These are diagnostic
fixtures, not examples of valid or verified signed OFD documents.

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_ROOT=/workspace/.toolchains/dotnet
python3 -B scripts/acceptance.py --dotnet "$DOTNET_ROOT/dotnet" --work-dir artifacts/sample-published
artifacts/sample-published/published/Ofdrw.Cli inspect-archive samples/documents/archive-signature-declarations/declarations-only.ofd --rules SIGNATURE
python3 -B tests/reference/archive_signature_probe.py --published artifacts/sample-published/published --output artifacts/signature-verification
```

Use a new output directory. The declaration command intentionally exits2 and
prints JSON issues. Default/mixed archive scopes and PDF/native/merge on either
declared index refuse with exit1/no output. An empty index yielding no presence
issues remains NOT_VERIFIED and does not remove the signed-declaration guard.
Only the default first DocBody is examined.17/23 bounded rule IDs is not full
OFD-A, cryptographic verification, conversion or repair. The env42 path is this
development environment's safety setup; consumers configure their own runtime.

The probe independently checks index types/order/default-body selection, unchanged
input and Chinese PDF text/bytes, opaque CRC failure and clean CLI refusals. Old
visual failures and platform/GUI/PDFUA/broad interoperability limits remain.
expected-files.json pins the distributable files byte-for-byte.
