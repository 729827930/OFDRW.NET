# Increment 32: bounded PDF transparency edge diagnosis

Investigation only, under `/workspace/OFDRW.NET`. Pinned OFDRW source is
`/workspace/ofdrw-upstream-reference`, commit
`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`. No product source, Git state,
renderer policy, coordinates, reference images, or tolerance was changed.

## Established result

The four max-channel-29 failures are reproducible **transparency-group edge
coverage differences** in the examined Splash outputs. They are not evidence
of a wrong Composite transform or rectangle intersection. An independently
authored PDF without OFD/product code reproduces them, including an isolated
transparency group without any SMask. This also means “SMask multiplication is
the sole cause” would be too strong. The initial coverage spill exists before
mask intersection; sampled alpha multiplication propagates it through masks.

The failure remains real: all four original tolerance-1 Splash gates stay
false. Cairo/native equality on these rectangles does not establish universal
PDF conformance or excuse the visible three-pixel mark in an analytically
empty intersection. No hard-clip fallback or threshold relaxation is proposed.

## Actual installed-tool and pixel evidence

PATH `pdftoppm` is an environment wrapper, **Poppler 26.05.0**. System
`/usr/bin/pdftoppm` and `pdftocairo` are **25.03.0**. The runtime manifest pins
the official 26.05.0 tarball SHA256
`6fef27ff04f37db43054c86bcdff6128c9fb1f6af4ef3c8b369a7e9abd68d0bb`.
That is the manifest's archive provenance, not a successfully fetched/archive
signature verification in this investigation. Tool paths, versions and hashes
are in the parent's `../tool-versions.json`; both Splash versions produce the
same four RGB hashes in `../system-poppler/comparison.json`.

| Page | Mathematical world intersection | Splash pixels > tolerance 1 | RGB populations labelled by representative candidate alpha |
|---|---|---:|---|
| 1 | [26,27]–[28,30] | 11 | alpha32:10; alpha4:1 |
| 2 | [26,29]–[34,35] | 28 | alpha32:16; alpha4:12; alpha1:1 |
| 3 | empty | 3 | alpha32:2; alpha4:1 |
| 4 | [28,29]–[36,37] | 32 | alpha32:16; alpha4:16; alpha1:1 |

The alpha1 candidate reproduces a difference of only one channel level, so pages2/4 have one additional
nonidentical pixel beyond the >1 count. All differences are outside the
analytic rectangle; no interior colour discrepancy was found. Page3's two
rectangles touch at x=28 without positive-area overlap, yet their separately
sampled masks share a nonzero boundary column.

For foreground RGB=(20,100,200) over white, candidate integer alpha32,4,1 gives exactly
RGB=(226,236,248),(251,253,254),(254,254,255), respectively. In particular,
round(235*32/255)=29 reproduces the maximum red-channel error. These RGB values
do not uniquely determine output alpha: **both31 and32** reproduce
RGB=(226,236,248) under the stated rounded integer blend formula. The table
classifies colours by representative candidates, not measured alpha populations.
Nested alpha
rounding gives `div255(32*32)=4` and `div255(32*4)=1`, where
`div255(v)=(v+(v>>8)+128)>>8`. This accounts for the observed edge, corner and
overlapping-edge colours without altering geometry. This numerical match does
not prove the per-mask/per-output-pixel alpha path. The actual gamma observations
below are separate direct evidence.

## Direct observation of the installed 26.05.0 binary

`aa_trace.c` is an independently authored MIT diagnostic interposer. It calls
the original `Splash::drawAALine` unchanged and only reads its AA buffer and
gamma entries. Its x86-64 offsets were checked against this exact installed
libpoppler.so.160 disassembly; it is not a general Poppler API or runtime
dependency. Three bounded disassemblies and the binary hash are retained.

The actual run recorded **940 fractional-coverage observations**: 924 had
4/16 sample bits and gamma-byte32; 16 had 1/16 bits and gamma-byte4. All had
line adjustment=false and opacity255. The read-only interposer's four output
RGB buffers remain byte-for-byte identical to both original Splash versions.
See `aa_trace.log`, `aa_trace_checks.json`, `coverage-analysis.json`, and
the owned `analyze_coverage.py` calculation.

This establishes actual sampled coverage and actual output preservation,
rather than inferring the sample count solely from a colour. The gamma values
match `round(255*(sampleCount/16)^1.5)`. The probe does **not** identify every
nested form call with a particular PDF object, nor prove which scanner
comparison initially includes the outside left/top sub-samples.

## Source trace, with version limits

Current `src/Ofdrw.Converter/PdfExporter.cs:242–306` makes one isolated,
DeviceGray transparency form per Clip, paints each Area opaque white, combines
successive Clip forms by `/SMask /S /Alpha`, and installs the combined form as
the graphic's Alpha mask. Areas within a Clip are painted into the same group;
separate Clips are multiplied through successive masks. There is no final
analytic polygon intersection before this sampling. The observed touching
case therefore remains nonzero whenever both separately sampled masks have
nonzero coverage at the shared boundary pixel. This is a bounded explanation
of this representation, not a proposed change to OFD union/intersection rules.

Official source retrieval was unavailable: GitLab/cgit/Debian web access failed,
and the official tarball/GitLab shell routes returned proxy403. No escalation,
installation or service was used; denied routes were stopped. One successful
read obtained the maintainer's mirror master `splash/Splash.cc`, linked from
the official Poppler site as a CI mirror. Its exact content SHA256 is
`4a1bbe5493e5fb9295a55873222aed74ef6455e2075f5ee1ae0a1b891f41311e`.
The release commit was not established; **commitSHA is null** in
`external-source-provenance.json`. Its git-blob SHA1 is content identity, not a
commit identity. Do not label this file as the installed 26.05.0 source.

That source shows the relevant mechanism at lines64–73 (4x4 gamma table),
1442–1488 (sample popcount to shape), 2364–2466 (fill scan conversion), and
964–998 (AA alpha/composite arithmetic). The installed binary separately shows
`drawAALine` counting four packed nibble rows, looking up the actual per-instance
gamma table and dispatching the pixel pipe. The mirror has since moved the
table out of the instance, so source and binary are explicitly not identical.
The retained constructor disassembly shows actual gamma-table construction;
the actual probe confirms the values used here.

Primary reference links:

- [Official Poppler releases](https://poppler.freedesktop.org/releases.html)
- [Official Poppler site and mirror link](https://poppler.freedesktop.org/)
- [Maintainer mirror mechanism, unpinned master](https://github.com/tsdgeos/poppler_mirror/blob/master/splash/Splash.cc#L1442)
- [Pinned OFD Clip model](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-core/src/main/java/org/ofdrw/core/pageDescription/clips/Clips.java)

Remaining causal limit: the exact installed-version scanner/source line and
the precise state difference between plain fill and isolated-group fill have
not been proved. A rectangle shortcut, group bitmap origin, stroke-adjust
state, or inclusive scanner endpoint must not be selected as the root cause
without further version-matched source/dynamic tracing. The available evidence
does support transparency-group edge sampling followed by alpha composition;
it does not support a broad Poppler bug/conformance verdict. The known upstream
Java Region-first action getter defect remains unchanged and unrelated.

## Next valuable missing Core dependency

Recommend **bounded nested PageBlock structure**, rather than additional
Composite or Region polish. The current fixed inventory has 112Partial,
458Pending, 0Complete; both `CT_PageBlock.java` and `PageBlockType.java` are
Pending. The former's lines13–78 explicitly model nested ordered blocks; the
latter's lines20–49 dispatch ordinary Text/Path/Image/Composite/PageBlock.
Pinned `ContentExtractor.java:134–136`, `PdfboxMaker.java:322–323`, and
`AWTMaker.java:495–498` actually recurse over these blocks.

First usable chain: immutable ordered block read/write; one shared bounded
depth-first traversal used by text extraction and graphics snapshots; preserve
original hierarchy/IDs in simple edits/merge; carry block provenance for
selection; native/PDF and template/composite content use the same scene order.
An initial policy could allow depth8 and charge every group/leaf against the
existing aggregate expansion budget (these are proposed limits, not spec or
upstream constants). Reject unknown group attributes, group Boundary/CTM,
actions, style/opacity, hidden extensions, nested resource cycles and unsupported
leaves explicitly. Do not treat a logical PageBlock as a PDF transparency group.
AWT's raw block Boundary adaptation at420–441 is a reference discrepancy to
isolate, not silently port. Acceptance needs independently constructed nested
order/text/geometry fixtures, hierarchy-preserving edits and actual Java getter
controls, not just a round trip or two new Partial statuses.

After that structural dependency, a separate high-value paint chain is opaque
`MapType=Direct` axial gradient fill: `CT_AxialShd`, `Segment`, `MapType`, `Extend`
are four Pending Core files. This should have its own colour interpolation,
coordinate, clipping and PDF shading evidence; it is not part of this diagnosis.

## Retention and reproducibility

Only owned analysis/scripts/JSON/report are candidates for documentation
recovery. `Splash-master.cc`, GPL text and installed binary disassembly remain
local diagnostic references; do not copy them into the MIT implementation,
tracked recovery bundle or release. Complete GPL2 text is retained locally as
`GPL-2.txt`; original source headers are preserved. No third-party source was
used in product implementation or linked into a runtime deliverable.

`source-manifest.json` records exact hashes of inspected product/upstream/tool
inputs and owned outputs. `aa_trace_checks.json` records the actual invocation.
Compile the own diagnostic with `cc -shared -fPIC -O2 aa_trace.c -ldl -o aa_trace.so`;
re-run only against the recorded x86-64 Poppler26.05 binary/layout. Run
`python artifacts/local-increment-32/upstream/analyze_coverage.py` to reproduce
the owned pixel/arithmetic checks from retained traces and images. No product
test-suite or build was run by this delegated investigation.
