# Increment96: bounded managed SM3 reference comparison

`ReferenceDigestComparer` now accepts explicit `CheckMethod="SM3"` alongside
existing exact `SHA256`/`SHA-256`. It compares raw CRC-checked package bytes,
including an empty part. It never canonicalizes XML or guesses absent/default,
case/space or OID aliases. This is an unauthenticated byte comparison, always
`NOT_VERIFIED`; it does not implement cryptographic signature validation,
SM2/SES/CMS, certificates, trust, time or signing. Declared SignedValue and
certificate/key-suffix references remain refused. Signed editing/rendering/PDF
refusals remain in force even if all listed digests match.

The pinned upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`
[OFDValidator.checkFileIntegrity](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-sign/src/main/java/org/ofdrw/sign/verify/OFDValidator.java)
selects its digest from CheckMethod and hashes raw file input. Only that bounded
loop is adapted. Its full validation pipeline and provider aliases are not
claimed. Original file SHA256 and scope are retained in local source evidence;
upstream MIT and all existing thirdparty notices remain.

The SM3 compression function is independently written in C# from the GB/T32905
algorithm, using the [public technical description](https://datatracker.ietf.org/doc/html/draft-sca-cfrg-sm3-02).
That description is an expired Internet-Draft, not an RFC or IETF endorsement.
No Bouncy Castle/IETF example implementation was copied and no runtime package,
Java service, external hashing command, native SM3 provider or key store is used.
The implementation uses constant bounded stack workspace and32-byte results.

Public positional record constructors/method signatures are unchanged. Hashes
are cached by `(canonical part, algorithm)`, while UniqueParts/UniqueBytes remain
physical-part counts. Every declared reference still reserves its input work;
requesting two algorithms cannot escape the aggregate work budget. All input
preflight completes before any referenced payload is read. Digest comparison
uses the existing fixed-time32-byte operation.

`NinetySixthTests` adds official abc/abcd*16 vectors, independent OpenSSL padding
and long-payload vectors, mixed algorithms on one part, exact/minus-one budgets,
mismatch/noncanonical/opaque/late-failure cases and signed transformation
refusals. `tests/reference/sm3_reference_probe.py` runs the actual CLI with an
empty PATH, uses installed OpenSSL through Python hashlib as an independent
oracle, and checks Chinese PDF text/pages/raw output and native pixels.
[Small reproducible documents](../samples/documents/sm3-references/README.md)
contain unsigned data only. Test dependencies do not become runtime dependencies.

The original80 SM3 input contains SHA256-valued CheckValues. It remains unchanged:
its old expected unsupported1 observation is explicitly false/superseded, and
current SM3 computes real mismatches and exits2. A separate correct SM3 input
must match and exit0. Other refusal and old visual gates are not relaxed.

Recovery96 reuses the existing source/frozen-fixture point with29451 active
objects, leaving3317 slots under the unchanged32768 cap. The95 native point,
master/completion and original providers remain separate required dependencies;
no frozen file or unique evidence is deleted or rewritten. This selects an
active cache, not physical reclamation or a permanent capacity guarantee.

Regression96 follows the changed source scope: full standalone suite/publish,
affected80 digest flow,95 text-stroke/94 precision controls, actual source and
32893 historical-path restoration, same-commit/SDK10.0.403/Linux raw publication
reproduction and bounded native recovery. The unchanged116-contract full replay
is retained as95 evidence, not claimed re-executed96; unrelated large sidecars
are not generated again. Measured commands, failures and final closure are
recorded separately in local96 evidence.

Full migration/full visual acceptance remain incomplete:14 modules0 Complete,
8 Partial,6 Pending;570 main Java file mappings175 Partial/395 Pending, not a
feature total or completion percentage. Windows/macOS/GUI/PDFUA/full shaping
and cryptographic signing/verification remain unaccepted. All prior visual
failures and their original thresholds/version-limited interpretations remain.
