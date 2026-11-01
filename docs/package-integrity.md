# Whole-package payload integrity

`OfdPackage.VerifyAllParts()` reads every classic ZIP entry, including unused
resources, empty files and directory payloads. It checks actual decompressed
length and CRC-32 against the central directory, and reports SHA256 of the bytes
actually read. It uses one 80 KiB buffer; it does not accumulate each entry in
memory. The package itself retains the existing bounded in-memory ZIP input.

```sh
Ofdrw.Cli verify-package input.ofd
Ofdrw.Cli verify-package input.ofd --max-total-bytes 268435456
```

The optional aggregate bound is charged before decompression. Existing package
entry/count/archive/uncompressed bounds and unsafe-path refusals still apply.
Failure returns a nonzero CLI exit with no successful JSON report. No file is
extracted and no target, external URI, XML DTD, action or signature is executed.

This checks central-directory **payload integrity**. Valid ZIP payloads can still
contain invalid XML, an invalid OFD, incorrect local-header metadata or malicious
document semantics. Decompression uses the BCL `ZipArchive` entry view; stricter
raw compressed-bitstream/trailing-data validation is not claimed. CRC and SHA256
do not authenticate a document. The command
always reports `NOT_VERIFIED` for cryptographic signatures; it does not resolve
signature targets, validate trust or implement OFD-A conformance. Existing
ZIP64/multi-disk and other unsupported ZIP behavior is unchanged.

The pinned Java `ofdrw-reader/.../ZipUtil.java` `unzipStream` reads all entries on
opening/extraction. This is an explicit pure .NET adaptation that permits callers
to request eager bounded payload checks while retaining lazy part reads and
avoiding filesystem extraction. It is not Java ZIP API or all-reader parity.

The independent probe is `tests/reference/package_integrity_probe.py`. It compares
actual bytes/CRC/SHA against Python `zipfile`/`zlib`/`hashlib`, retains corrupt
STORED/DEFLATED unused-resource specimens, and exercises the published CLI from
an empty directory with an empty PATH. Chinese PDF text/order and native pixels
use the existing licensed four-page sample. Old renderer failures retain their
original thresholds; Windows/macOS, GUI, PDF/UA and broad interoperability remain
unverified.
