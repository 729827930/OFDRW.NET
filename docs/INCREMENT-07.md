# Increment07: safe append merge, RGB ICC and stroked font clips

Historical milestone. [INCREMENT-08.md](INCREMENT-08.md) adds actual measured automatic paragraph/image/table flow and records the remaining native small-font accuracy diagnostic.

Continues from `36032416ea357e344b4e28cc730fa33578b9fef3`. Upstream remains `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`, Maven2.5.0. Root MIT copyright/license is unchanged. The eleven-project .NET10 solution adds `Ofdrw.Tool`; execution remains pure BCL C#, with no Java/native/PDF/codec runtime package.

The usable path is now **multiple supported OFDs → one document with ordered pages → independently readable/renderable PDF**. Full port scope is unchanged; layout/pagination, mix/overlay, page deletion, full conversion, signing, crypto and archive modules remain incomplete. Inventory is **71 Partial / 499 Pending / 0 Complete**, **6 Partial / 8 Pending modules**. Three tool-file mappings became Partial; these counts are not a completion percentage.

## Actual merge behavior

```sh
dotnet build OFDRW.NET.sln -c Release
dotnet run --project samples/Ofdrw.Cli -c Release -- merge-ofd merged.ofd first.ofd second.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- inspect merged.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf merged.ofd merged.pdf
```

The CLI appends all document bodies/pages from each input in argument order, creating one new document. Library `MergeSource` selects one document body and an optional ordered, one-based page list, including repeats. Caller readers remain open. For example, `OfdMerger.Write([new MergeSource(a, Pages: [2, 1]), new MergeSource(b)], "merged.ofd")` uses explicit reader instances.

| Concern | Implemented behavior |
| --- | --- |
| Identity and resources | Cache by source reader/document/effective catalog, never basename. Fresh global IDs for pages, templates, layers, blocks, objects and resource declarations. Resolve Font/ResourceID/DrawParam/Relative/ColorSpace in the original host/template scope, validate kinds/cycles/missing references and rewrite them. Glyph IDs, CGTransform counts/positions and physical text deltas are preserved. |
| Page overrides and defaults | Host PageRes and template PageRes are bound separately. After binding, output resource IDs are globally unique and declared through absolute package PublicRes locations. Implicit default color spaces become explicit on colors, including inherited DrawParams; different source defaults cannot leak into another page. |
| Templates and areas | Referenced templates are copied once per source document/ID, with names/order and their own resources. Host effective four-box area is materialized; templates without Area inherit their original document's area/A4, not the merged document default. All physical origins and Application/Content/Bleed boxes survive. Nested templates explicitly reject. |
| Binaries and paths | Resolve original package-relative/absolute locations under existing path guards. Copy exact opaque font/image/profile bytes to generated SHA256 names; deduplicate identical binaries, preserve safe extensions. No host extraction. Remaining byte caps are applied before part decompression. |
| Output and identity | Protected atomic new file; stream semantic failure leaves existing bytes unchanged. New default DocID is deterministic32-hex UUIDv8 with version/variant bits derived from length-framed content hashes, not a signature/authenticity claim. Sample CLI generation now also uses UUID DocIDs. |
| Signed and unported input | A Signatures declaration in any input body refuses the entire merge, including malformed/empty declarations. No copied signature is presented as valid after editing. Actions, annotations, attachments, permissions/encryption, unknown XML attributes/objects/resources and other unported semantic structures refuse rather than disappear. |

This is a strict append/selection subset, not a lossless whole-document editor. It creates new metadata (or accepts caller-supplied `DocumentInfo`), does not combine original metadata histories, and copies only templates needed by selected pages. It does not overlay pages, migrate annotations or preserve signed bytes. Font/image registration and merge retain opaque bytes; **merge alone is not full font/image validation**. Actual PDF/native output still decodes supported data and fails explicitly on corrupt/unsupported assets. A large valid merge may exceed the separate PDF exporter limits.

Pinned reference paths are `ofdrw-tool/.../merge/OFDMerger.java`, `DocContext.java`, `PageEntry.java`, core `CT_DocInfo.java` and page/area/resource models. Deliberate differences from Java: no basename-only cache, missing-resource→0, destination deletion, discarded effective/template areas, or silently skipped unported annotations. Byte-level editing/signature parity is not claimed.

## Image ICC and font clipping

Original `IccRgbProfile` implements a bounded **v2/v4 RGB input/display, D50-adapted XYZ matrix + curve/parametric TRC → sRGB** transform. JPEG APP2 ICC chunks are assembled by checked sequence/count, limited to1MiB. Tag counts/extents/alignment/aliases, required tags, matrix/curve ranges, monotonicity and finite values are checked. Conversion uses relative colorimetric intent with no black-point compensation. LUT/multiprocess/HDR/calibration, CMYK, non-D50 subsets and general profiles explicitly reject. PNG iCCP and OFD vector ColorSpace.Profile conversion remain unsupported.

For profiled JPEG, decode→actual transformed RGB pixels→separate Flate RGB PDF image; the exporter does **not** label original profile-space DCT bytes as DeviceRGB. Plain JPEG retains its original DCT stream only after actual decode validation. Neither branch rasterizes whole pages. Existing Type3 vector glyph/Unicode output remains distinct from original binary TTF/OTF embedding.

PDF clips now accept **filled/stroked Path and Text** and bounded Area DrawParam pen inheritance. Composed area/object transforms execute as PDF CTMs so nonuniform scales, shear/reflection and TransFlag transform the pen geometry correctly. Glyph Size/HScale affects outlines; the pen width stays in area millimetres. Separate Areas union and Clip groups intersect; collapsed areas paint no region. Clip text does not become searchable document text. Boundary-bearing/nested clips and native raster stroke/text clipping remain explicitly unsupported; the native polygon evaluator was not broadened silently.

Primary format facts: [ICC specification](https://www.color.org/specification/ICC.1-2022-05.pdf), [ICC sRGB registry](https://registry.color.org/rgb-registry/srgb), [UUIDv8](https://www.rfc-editor.org/rfc/rfc9562.html#name-uuid-version-8), and the pinned MIT OFD model sources. No codec/CMM/UUID library implementation was copied.

## Validation actually run

Platform: **Debian13 linux-x64, SDK10.0.403 / .NET10.0.14**. Framework-dependent published apphost runs from fresh directories with an empty executable PATH and only DOTNET_ROOT supplied. Java and independent image/PDF tools run only in isolated test processes.

| Gate | Result |
| --- | --- |
| Release and regressions | **144/144**, zero build warnings/errors; [JUnit](verification/increment-07-tests.xml) |
| Fresh publish | **23 steps**; [report](verification/increment-07-acceptance.json) |
| New merge/ICC/clip acceptance | **35 CLI/tool checks**; [report](verification/increment-07-merge-acceptance.json) |
| Prior PDF / image / drawing regressions | **51 / 98 / 16**; [PDF](verification/increment-07-pdf-regression.json), [images](verification/increment-07-images-regression.json), [drawing](verification/increment-07-drawing-regression.json) |
| Independent sol suite/apphost | **144/144** and separate published merge/PDF/render probes; [JUnit](verification/increment-07-independent-tests.xml), [apphost](verification/increment-07-independent-final-apphost-report.json) |

The main fixture merges three generated real OFDs into five pages, with two identically named input files, colliding source IDs/DocIDs/resource paths, two templates, page/template font overlays, Relative parents, GRAY/RGB defaults, nonzero physical origin, all four area boxes, JPEG/PNG/ICC, Chinese/ffi and stroked CJK text clipping. A renamed OFL derivative has genuinely different CFF outlines and hmtx metrics (X scale0.8), so a font mix-up is visually observable. Exact source/derivative hashes and license provenance are recorded; no new external font source was adopted.

All five source-vs-merged Poppler page images are **byte-for-byte identical**. pypdf content-order text and Poppler geometric-layout text each match their original source pages. Their reading orders differ, so they are compared per tool rather than falsely equated. Independent ZIP/XML checks verify fresh IDs/MaxUnitID, referenced locations and binary dedup; source ZIP hashes remain unchanged.

Pinned original Java OFDReader now reads all five pages, exact host literal text, seven font descriptors and image resources; ImageIO decodes the actual pictures. This is metadata/text/resource validation, not Java full-page rendering. Generation canonicalizes the prefix to `ofd` **without changing the validated namespace URI**, and emits absolute PublicRes paths to avoid observed Java prefix-dispatch/nested-relative-path failures. The reader's namespace allowlist was not weakened.

Owned plain/linear-profile JPEG charts match Pillow+LCMS2.19 exactly in the main gate. Independent16-profile matrix/TRC tests matched LCMS within **1/255**, worst mean≈0.05686;14 malformed/unsupported profiles failed without PNG. Existing72-case JPEG corpus still passes. CJK stroke-clip FreeType/circular-pen mask IoU **0.977112**, bounds within1px. Independent nonuniform path/text stroke references have IoUs≥0.99537, no differences beyond1px. Main analytical path/text/shear/large-font pen checks retain≥0.95 and1px bounds gates.

Failures and findings are retained, not counted as successful first attempts: [resolved record](verification/increment-07-resolved-findings.json), initial [reading-order oracle](verification/increment-07-resolved-reading-order-oracle.json), [stroke-AA oracle](verification/increment-07-resolved-stroke-aa-oracle.json), [Java interoperability limitation](verification/increment-07-resolved-java-interoperability.json) and [build namespace fix](verification/increment-07-resolved-build-namespace.json). The initial limit-test fixture reused one cached template, so it correctly did not exceed a one-template cap; that test was corrected to use two distinct contexts. Review also fixed missing template area inheritance, invalid64-character generated DocID and hash lifetime on argument failure.

No known final supported-gate failure remains. **Windows/macOS, other viewers, broad real-world schema/visual parity, full ICC/complex shaping/font formats, PDF/A/UA, layout/pagination, full upstream tests and cryptographic/archive interoperability have not been accepted.** [Review history](REVIEW.md) separates current evidence from those gaps.

## Limits, samples and recovery

Merge defaults:128 selected document sources,1000 pages,1000 templates,100k resource instances,1M checked XML nodes,10k parts,64MiB per part,128MiB staged total,64MiB binary reads. Distinct reader/path reads count even if bytes later deduplicate. CLI additionally caps16 physical inputs and128MiB **actual compressed snapshots** (per-input existing100MiB limit), closing a preflight-only file-size race. Boundary lexical size is bounded; existing ZIP/XML/path/font/render/export limits still apply. These are conservative operation budgets, not an exact process-RAM or CPU-time guarantee.

```sh
python3 scripts/acceptance.py --dotnet /path/to/dotnet --work-dir /tmp/ofdrw-base-new
python3 scripts/acceptance_merge.py --published /tmp/ofdrw-base-new/published \
  --dotnet-root /path/to/dotnet-root --test-assets /tmp/ofdrw-base-new/assets \
  --work-dir /tmp/ofdrw-merge-new [--java-classpath /path/to/audited-classpath.txt]
python3 scripts/preserve_merge_samples.py --merge-work /tmp/ofdrw-merge-new
```

Audited installed tools/exact versions are required; scripts install nothing. Persistent examples: `artifacts/samples/increment-07/merged.ofd`, `merged.pdf`, five `merged-N.png` pages, original owned inputs, ICC charts and clip references. Notices include code MIT, Adobe/OFL copyright/license, derivative provenance and test-CMM notice. Prior increment05/06 samples remain intact. One current `OFDRW.NET.samples.zip`, complete-history `OFDRW.NET.bundle` and combined `OFDRW.NET.recovery.tar.gz` are refreshed; duplicate large historical wrappers are not accumulated. Manifests/hashes and fresh clone/fsck/independent sample reopening are verified before delivery. Binary artifacts are Git-ignored, so the Git bundle alone does not contain the samples.

Recover by extracting the tar, cloning its bundle and unpacking the sample ZIP under restored `artifacts/samples`; follow `RECOVERY.txt`. Next work is an actual layout/line-break/pagination slice atop measured fonts, broader structural merge features and explicit signature invalidation policy for future edit modes, then GM/ASN.1/SES/signature interoperability. No placeholder success API was added. No verified new GitHub remote is available; no push, NuGet publication or deployment occurred, and no unrelated repository/data/credentials/services were accessed.
