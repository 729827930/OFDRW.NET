# Bounded Gray16/RGB16 PNG input

Current extension: [static GrayAlpha16/RGBA16](PNG16-ALPHA.md) adds an explicit
high-byte alpha display policy. The text below records the original195/196 scope;
its former continuous-alpha refusal is superseded only by that bounded extension.

The shared managed PNG decoder now accepts color types0(gray) and2(truecolor) with
16-bit network-order samples, both noninterlaced and Adam7, using all five byte filters.
This closes the image-codec dependency for raw image resources, image-page import,
Canvas crop/flow images, image annotations, Native rendering and PDF/SVG conversion.
The returned `PngImage.Rgba` remains RGBA8 with its existing constructor/API.

The chosen display reduction keeps each RGB sample's high byte (`sample >> 8`), a
permitted lower-precision method in [PNG3 clause13.12](https://www.w3.org/TR/png-3/).
It is not full16-bit output, rounding-to-nearest, HDR or color management. Low RGB bytes
are not retained in decoded RGBA8 or derived PDF/SVG display output. Original encoded
PNG bytes remain intact in OFD import/writer paths by default; explicit NormalizePng
re-encodes the already reduced decoded RGBA8 codes, not the original16-bit precision.

A tRNS color key is compared against the **complete original16-bit** gray sample or
RGB triplet before any RGB reduction, as required by that same PNG clause. A pixel
matching the key gets alpha0; other pixels get255. Hidden RGB high bytes are retained.
Neighboring source samples with identical high bytes and different low bytes can thus
correctly have different opacity. Continuous16-bit alpha types4/6 still refuse: silently
reducing those alpha values is outside the current precision contract. Indexed16 is
invalid; existing gamma/ICC/HDR/animation refusals remain. No fallback re-encoding or
profile stripping is performed to make unsupported files pass.

Before inflate/allocation,16-bit scanlines must fit the old worst-case RGBA8 envelopes:
raw filtered arrays≤20MiB, decoded scanline arrays≤16MiB. Original32MiB input and4M-pixel
bounds remain. The Adam7 check sums actual nonempty pass rows and pixel coverage before
allocation, with byte-bpp2(gray)/6(RGB). RGB16 therefore supports at most2,796,202 pixels
under the decoded-byte cap:16,777,212B,4B below16MiB, the maximum whole-pixel boundary.
Gray16 can retain the original4M-pixel limit. The bounds concern these arrays, not
whole-process RSS; existing consumer processing counters remain abstract budgets,
not exact CPU-work measurements. Aggregate image/cache/canvas/annotation limits remain.

Pinned upstream cfff87a210109080fbdf2bdf4025da5c3a70d3a3 delegates decoding through
`layout/element/Img.java` and ImageIO/reader image helpers. This is an original managed
bounded dependency adaptation, not full Java API/ImageIO parity. PNG3 defines the byte
order, filtering, pass geometry and exact color-key comparison; no external codec code
was copied. Existing1/2/4/8-bit decoding branches and their frozen failure images remain.

`PngWideTests` covers byte filters, full-word transparent keys, hidden RGB, tiny/empty
Adam7 passes, unsupported16-bit alpha/profiles, corrupt/short/extra streams, pixel and
pre-inflate byte bounds, maximum integral-pixel boundary, import identity/normalization
budgets, actual Chinese templates/image annotations/clips, Canvas/flow and page edits.
The first5/7 record is retained: two correct InvalidDataException refusals were initially
missed by the test helper. The first ordinary1484/1485 record is also retained: an old
valid Gray16 black fixture had an Unsupported assertion. That **same input** now has an
exact `[0,0,0,255]` assertion; other invalid combinations still refuse. No old pixel
reference or zero threshold was changed. Final target7/0 and ordinary1485/0+23 checks pass.

The published CLI probe makes65 calls (49success/16expected refusal), including absent
and existing output preservation. Eight FFmpeg7.1.5 RGBA64BE references agree exactly
with the fixed high-byte policy; four gray Pillow raw16 rasters also agree with those
original words. Nine source-vs-explicit-RGBA8 Native/Cairo/RSVG controls are zero, covering
Chinese templates, body alpha/clips, image annotations, rotation, duplication and crop
on the compared first pages. PDF Unicode is checked for all original/edited/cropped pages.
The merged OFD/PDF is built and checked for five PDF pages; merged pixels and merged
Unicode were not independently compared. These are same-backend controls, not cross-backend equality.

Strict ordinary Pillow12.3.0 `convert('RGBA')` surface comparisons remain **6/8 false,
probe exit1**: both gray opaque cases174channels/max241, both gray-key cases186/max255,
and both RGB-key cases12/max255; opaque RGB cases are zero. Original inputs and actual
surface/reference images are saved. For a gray key word4779(0x12AB), raw references
agree, the declared upper-byte result is `(18,18,18,0)`, while that Pillow conversion
returns `(255,255,255,255)`. Gray surface RGB fits `min(word,255)` over this tested corpus,
an empirical model only. RGB16 already appears as an RGB8 surface while full16-bit keys
remain in metadata; the measured key pixel is opaque instead of raw-reference alpha0.
Installed Python wrapper hashes/locations are recorded; its C conversion order has not
been inspected. These observations do not prove all Pillow versions or every underlying
C behavior. No thresholds/reference inputs were adjusted to erase these failures.

Evidence: artifacts/local-increment-195; user-viewable files:
[samples/documents/png16](../samples/documents/png16/README.md). Old JPEG/EXIF/GIF/TIFF/
Cairo/Splash failures, admin-blocked HTML, Windows/macOS/GUI/PDFUA/interop unverified
status and cryptographic NOT_VERIFIED remain. No whole-module or whole-visual pass.

## Follow-up196: conversion diagnosis and all-page merge checks

The preceding195 results remain frozen. The original eight ordinary Pillow12.3.0
surface comparisons were replayed with the same inputs, references and zero tolerance:
**six still fail with exactly the original channel counts and maxima**. No runtime
decoder change was justified by this investigation, and the combined strict probe
still exits1. These failures have not been relabelled as passes.

Two PNG-free controls exhaust all65,536 unsigned values in Pillow `I;16` and `I;16B`:
ordinary RGBA conversion produces `min(word,255)` RGB for every value, whereas the
declared display policy uses `word >> 8`. Thus the gray mismatch can arise without a
PNG decoder. Four separately labelled gray raw-word references first compare the full
original tRNS key, then reduce RGB; they match the captured FFmpeg raw16 references.
They do not replace the original ordinary-surface comparisons.

For RGB16 transparent keys, two distinct source words can become identical RGB8 pixels.
A PNG-free two-pixel control demonstrates that retaining a16-bit key on that RGB8
surface yields alpha `[255,255]`, while merely shifting that key yields `[0,0]`;
the original full-word result must be `[0,255]`. Both naive comparison methods lose
necessary low-byte information. The original two RGB-key surface failures remain.
These are bounded observations of Pillow12.3.0 and this tested conversion path, not
a claim about every Pillow version, PNG file or compiled C dispatch route.

The official Pillow12.3.0 HTML source view returned an `I16_RGB` clamp body consistent
with the integer control. The subsequent official Raw link was restricted; that
fetch was stopped and no alternate route was attempted. Complete C dispatch and
transparency implementation correspondence remain unverified. The primary format
basis remains [PNG3 sample-depth rescaling](https://www.w3.org/TR/png-3/#13Sample-depth-rescaling),
including full-word tRNS comparison before precision reduction.

The follow-up also closes the earlier **merge validation gap**, without changing
merging code. All five freshly merged pages and all five frozen195 PDF pages have
their complete extracted Unicode compared to literal pre-merge8-bit-control page
mapping (edited1,edited2,edited3,original1,original2); Chinese form text, dimensions
and rotation are checked. Twenty pixel pairs are zero at the unchanged zero threshold:
five each for current Native, current Cairo PDF, frozen195 Cairo PDF and current RSVG
against the corresponding unmerged8-bit control in the same backend. This does not
assert Native/Cairo/RSVG equality to one another. Declared merged image resource roles
are followed and their original16-bit PNG bytes are checked unchanged. The C# pipeline
test additionally compares all five native pages to their pre-merge source pages.

Actual reruns: targeted7/0, full suite1485/0, ordinary acceptance23 checks and34 published
CLI calls. The diagnosis passes; the strict whole-visual predicate remains false because
the original six surface failures remain. No browser, push, deployment, fresh full-tree
restore or binary-reproducibility run is claimed for this diagnostic-only follow-up.
See [diagnosis and merged samples](../samples/documents/png16-diagnosis/README.md),
`tests/reference/png16_surface_diagnosis.py`, `scripts/acceptance_png16_merge.py` and
`artifacts/local-increment-196`. Earlier visual/platform/signature limits still apply.
