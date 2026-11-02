# Bounded mutable package drafts

```csharp
var package = fixedDocument.BuildPackage();
var root = package.GetMutableDirectory();
root.CreateDirectory("Extra").CreateDirectory("Empty");
var metadata = root.ReadXml("OFD.xml");
// Apply an intentional metadata change, then explicitly commit its snapshot:
root.PutXml("OFD.xml", metadata);
root.GetDirectory("Doc_0/Res").PutPart("new.bin", new byte[] { 1, 2 });
package.Flush("new.ofd");
```

`GetMutableDirectory` looks up an existing address; `CreateDirectory` creates or
marks one direct child as an explicit ZIP directory. `PutPart` replaces a direct
file using a private copy; `ReadPart` returns a copy. `PutXml` commits a bounded
snapshot immediately, and `ReadXml` returns a detached document. Later changes to
either XML object do not alter the package. `RemovePart` removes a direct file and
returns false if absent; it never removes directories. Explicit directories stay,
while inferred ancestors disappear when their last descendant is removed. A saved
view of a vanished inferred directory fails until that address exists again.
Name lists are immutable Ordinal UTF-16 snapshots; mutable builders are not thread-safe.

Every new API access revalidates current state, including parts added through the
legacy API. Mutations preflight a candidate tree before copying/committing data.
Bounds: 10000 ZIP records, 16384 directory nodes, 32 path components, 4096 UTF-16
characters per path, 1MiB aggregate input-name characters, 4MiB prefix-character
work, 16MiB per part and 64MiB total decoded part bytes. XML additionally refuses
DTD, depth above256, more than100000 nodes/attributes and above4MiB input characters;
serialization has a hard16MiB output bound. Failed mutations leave the draft intact.
Direct mutation names reject separators, dot segments, URI/drive and control syntax.
Invalid UTF-16 surrogate sequences reject before commit instead of becoming different
UTF-8 ZIP names; valid supplementary scalars and normalization forms remain distinct.
Lookup references normalize and must remain inside the selected subtree.

`Flush` writes the **entire builder**, including explicit empty directory records,
with deterministic timestamps and ordering. It does not clear state or flush only
changed files. File output completes a sibling temporary file before moving it,
refuses overwrite by default and requires a trusted parent directory. This is not
a power-loss durability guarantee. Stream output is not transactional: target I/O
can leave partial bytes; `leaveOpen` defaults to true. The previous `Write` API
continues its file-only behavior and byte representation; use `Flush` to retain
explicit empty directories created by this API.

This is package authoring/builder-stage editing, not an existing-OFD import editor.
It does not repair OFD references, IDs, schemas, permissions or signatures. Removing
or replacing referenced parts can make a document invalid; callers must use the
appropriate higher-level editor for semantic changes. No signature preservation
or cryptographic verification is implied. Parts remain in memory. The original ZIP
reader still buffers input, and `CopyPartTo` retains its two-pass80KiB and possible
partial target-stream I/O behavior.

Pinned MIT `VirtualContainer.java` addRaw/putObj/obtainContainer/deleteFile/flush
provides mutable filesystem/cache behavior. Its retained source SHA256 is
35a03e078da2e83ce2b3039bb56451560f6ac2f1b309322c225b2cd737e31b7f
at upstream cfff87a210109080fbdf2bdf4025da5c3a70d3a3. Here no unpacked filesystem,
live mutable XML identity, parent changes, typed factory, partial flush or complete
class parity is implemented. The existing VirtualContainer mapping remains Partial;
14 modules and570 source-file mappings remain0/9/5 modules and0/204/366 mappings
(Complete/Partial/Pending), not feature completion percentages.

```sh
Ofdrw.Cli create-container-sample caller-licensed-font.otf new.ofd
Ofdrw.Cli create-container-sample caller-licensed-font.otf baseline.ofd --baseline
```

The sample creates a fresh two-page Chinese OFD with embedded font/image, changes
metadata and image through draft views, removes a temporary part and retains an
empty explicit directory. Independent ZIP/XML/Pillow/pypdf/Cairo checks compare
unchanged payloads, Chinese text, native/PDF image colors, page editing and merging.
No new dependency or font asset; existing MIT, actual Apache NOTICE and OFL apply.
HTML/browser are not invoked; the administrator-blocked local chain is not pushed.
Old visual failures and thresholds, NOT_VERIFIED, Win/mac/GUI/PDFUA/broad interop
and full-migration gaps remain as previously recorded.
