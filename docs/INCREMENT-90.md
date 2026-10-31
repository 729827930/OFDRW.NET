# Increment 90: bounded TIFF Deflate image dependency

Fixed upstream: `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`. The Java reader/converter image chain delegates decoding to ImageIO. This increment extends the existing managed TIFF dependency adapter. It does not claim an additional whole Java class or API: 14 modules remain 0 Complete / 8 Partial / 6 Pending; 570 main Java source-file mappings remain 0 Complete / 171 Partial / 399 Pending.

## Product behavior

Classic single-IFD TIFF Compression8 and32946 now accept one zlib stream per strip, unsigned Gray8/RGB8, II/MM byte order, top-left chunky or RGB component-plane strips and Predictor1/2. Predictor2 resets for each row/component plane. Existing raw/PackBits/LZW paths and their work accounting remain unchanged. Unsupported TIFF interpretations remain explicit failures.

`ZlibInflater` is independently authored managed C# based on [RFC1950](https://www.rfc-editor.org/rfc/rfc1950) and [RFC1951](https://www.rfc-editor.org/rfc/rfc1951), without copied codec source or a new runtime package. It checks CMF/FLG, declared window, stored LEN/NLEN, fixed/dynamic canonical Huffman structure, repeat bounds, EOB, reserved symbols, history/output bounds and Adler32 over the pre-predictor bytes. The reader permits ignored padding bits but refuses any extra full compressed byte, concatenated data or incorrect strip output size. Preset dictionaries are unsupported. Raw deflate and gzip are not TIFF zlib fallbacks.

Workspace and geometrically bounded decoded-strip storage are charged before allocation and reused across strips. The existing32MiB input,4Mi-pixel,4096-strip and default64Mi-work limits are unchanged; valid geometry alone does not guarantee a stream fits the work budget. Returned pixels and input ownership remain isolated. Late-strip failure never registers a partial image or consumes its next resource identity.

## Actual validation

Owned reproducible input controls cover stored/fixed/dynamic blocks, long15-bit codes, literal-only empty distance sets, repeat across alphabet boundary, overlapping and cross-block history,32768-distance references,256-window controls, mixed strip workspaces, both compression numbers, both byte orders and Predictor/planar combinations. Python zlib and Pillow/libTIFF independently encode/read positive inputs. No external image/font asset or codec source was added.

The standalone suite contains829 groups including seven new Deflate groups. The real workflow records214 calls with100 expected refusals,48 exact decoded inputs, isolated Java public ImageIO observations, CJK4/5/9-page generation/edit/merge, independent PDF streams/Unicode and strict native/Cairo/Splash PNG controls. All48 new Java raw-raster comparisons succeeded in the recorded Debian JDK21.0.12.1 environment. This does not generalize all Java releases or all TIFF encodings.

Independent published-DLL probes compare94 old positives' pixel bytes/dimensions/WorkUnits exactly and48 old negatives' refusals, plus48 new positives,24 new negatives,9 separately constructed streams,57 exact/minus-one budgets and late Adler registration atomicity. The portable reviewed consumer lives under `tests/reference/deflate_consumer`; old DLLs are explicit test references, never runtime dependencies. The sample under `samples/documents/deflate-tiff` has nine byte-reproducible commands and original encoded TIFF preservation.

Final delivery gates additionally require same-commit/SDK10.0.403/Linux27-file raw publish reproducibility, a fresh source/fixture restore, the full historical replay and independent runtime replay, and actual closed-evidence rehydration. Local delivery records are the source of final gate outcomes. Expected error exits are not visual acceptance.

## Recovery and limits

The immutable increment89 master, completion and all provider bytes remain available. The new90 primary point initially selects the same32,893 historical fixture paths but does not materialize the1,494 old `native-objects/<sha>` aliases (99,540,724 bytes of closed-cache payloads). Those objects remain in the unchanged provider catalog and the original89 point remains byte-for-byte intact. This is a new point's unfold selection, not deletion, rewriting frozen history or a persistent-space saving. The policy proof independently validates both maps, exact removed-alias set and recovery of every removed direct payload and the old native manifest. Functional replay must prove no consumer relies on those synthetic paths.

Only new evidence uses ordinary direct objects and reuses existing content; no new historical ZIP identities are required. Canonical private checkouts must be actually preserved/restored and retired before the larger functional restore. Every later snapshot/provider/cohort stage preflights its own disk allocation and retains128MiB. All Git verification disables optional locks to avoid refreshing sealed index metadata. SDK callers source env42, explicitly disable development-certificate generation and retain the existing CLI Home.

Original TIFF/GIF/PackBits/LZW-JDK, image-page, TTF/Cairo/Splash/AWT false observations keep original inputs and thresholds. Metadata, permissions and checksum equality do not authenticate signatures: state remains NOT_VERIFIED. Full shaping, image/renderer/layout/converter/signing parity remain incomplete; Windows/macOS/GUI/PDF/UA are unverified. Upstream MIT, separately documented Apache-derived source/NOTICE and SIL OFL font terms remain distinct and preserved.
