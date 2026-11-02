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
Eager verification also precharges compressed read-work against the actual ZIP
byte length; repeated overlapping ranges cannot multiply this decoding budget.
Failure returns a nonzero CLI exit with no successful JSON report. No file is
extracted and no target, external URI, XML DTD, action or signature is executed.

Whole-package verification supports unencrypted STORED/DEFLATED classic ZIP
entries. Payload reads, including lazy `ReadPart`, now explicitly refuse other
compression methods. Unreferenced payloads remain lazy. Compressed extents
are read directly; a forged smaller declared output length plus its prefix CRC
cannot hide additional DEFLATE output behind a size-limited BCL entry view.
`ReadPart` also uses that checked stream and stops at the declared byte bound;
it does not decompress an unreferenced payload merely to read another part.

This checks central-directory **payload integrity**. Valid ZIP payloads can still
contain invalid XML, an invalid OFD, incorrect local-header metadata or malicious
document semantics. Public BCL `DeflateStream` performs decompression; stricter
raw compressed-bitstream/trailing-data and data-descriptor validation is not claimed. CRC and SHA256
do not authenticate a document. The command
always reports `NOT_VERIFIED` for cryptographic signatures; it does not resolve
signature targets, validate trust or implement OFD-A conformance. Existing
ZIP64/multi-disk and other unsupported ZIP behavior is unchanged.

The pinned Java `ofdrw-reader/.../ZipUtil.java` `unzipStream` reads all entries on
opening/extraction. This is an explicit pure .NET adaptation that permits callers
to request eager bounded payload checks while retaining lazy part reads and
avoiding filesystem extraction. It is not Java ZIP API or all-reader parity.

The measured .NET 10.0.14 entry view accepted a DEFLATED 1000-byte payload as a
declared 999-byte prefix with that prefix's CRC. The original four-case control
is retained. Both eager verification and lazy part reads now consume the bounded
compressed extent without passing a declared output size to the inflater.
Public source context: [.NET ZipArchive](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.IO.Compression/src/System/IO/Compression/ZipArchive.cs)
and [ZipArchiveEntry](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.IO.Compression/src/System/IO/Compression/ZipArchiveEntry.cs).
Those version 10.0.0 sources are context for directory order/entry handling,
not proof of every detail in the tested patched runtime or all runtime versions.

The independent probe is `tests/reference/package_integrity_probe.py`. It compares
actual bytes/CRC/SHA against Python `zipfile`/`zlib`/`hashlib`, retains corrupt
STORED/DEFLATED unused-resource specimens, and exercises the published CLI from
an empty directory with an empty PATH. Chinese PDF text/order and native pixels
use the existing licensed four-page sample. Old renderer failures retain their
original thresholds; Windows/macOS, GUI, PDF/UA and broad interoperability remain
unverified.

For an explicitly selected original file part, `OfdPackage.CopyPartTo` and CLI
`export-part` now offer bounded two-pass streaming export with CRC-first target
admission. This does not verify unselected parts or parse payloads; see
[INCREMENT-110.md](INCREMENT-110.md) for caller-stream/file failure semantics.
