# Package integrity samples

`intact.ofd` is a small self-generated OFDRW.NET drawing with an additional
unused Chinese text part. `corrupt-stored.ofd` differs by one payload byte while
retaining the original CRC; it is intentionally corrupt.

```sh
Ofdrw.Cli verify-package intact.ofd
Ofdrw.Cli verify-package corrupt-stored.ofd # expected exit 1, no success JSON
```

`expected.json` is independently calculated with Python zipfile/zlib/hashlib.
Success means payload length/CRC/SHA only, not valid XML/OFD-A, cryptographic
verification or trust. Do not use CRC/SHA as proof of a signer's identity.
See [exact limits](../../../docs/package-integrity.md).

Provenance: composition of the existing self-generated MIT sample
`../png-export/physical.ofd` plus original text. No fonts, private documents or
third-party image assets were added. The larger Chinese PDF/native/merge
acceptance reuses `../archive-reference-clips/` without duplicating its fonts.
